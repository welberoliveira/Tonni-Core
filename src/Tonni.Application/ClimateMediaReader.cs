using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed class ClimateMediaReader(string? python, string script, string? whisperModel, FileVerification verification)
{
    public const int UploadLimit = 8 * 1024 * 1024;
    private static readonly SemaphoreSlim LocalReaders = new(2, 2);
    private const string Unavailable = "A leitura automática deste material precisa estar configurada no servidor. Use o texto para revisar os dados.";
    public bool Available(string type) => Exists(python) && Exists(script)
        && (type != ClimateAssetImports.Audio || Path.IsPathFullyQualified(whisperModel ?? "")
            && File.Exists(Path.Combine(whisperModel!, "config.json"))
            && File.Exists(Path.Combine(whisperModel!, "model.bin")) && File.Exists(Path.Combine(whisperModel!, "tokenizer.json"))
            && (File.Exists(Path.Combine(whisperModel!, "vocabulary.json")) || File.Exists(Path.Combine(whisperModel!, "vocabulary.txt"))));

    public async Task<string> ReadAsync(string type, Upload upload, CancellationToken ct)
    {
        if (!Available(type)) throw new ExternalUnavailable(Unavailable);
        if (upload.Length is < 1 or > UploadLimit) throw new InvalidData("Selecione um arquivo de até 8 MB.");
        await using var data = new MemoryStream((int)upload.Length);
        await upload.Content.CopyToAsync(data, ct);
        var bytes = data.ToArray();
        if (bytes.Length != upload.Length) throw new InvalidData("O arquivo chegou incompleto.");
        var extension = Path.GetExtension(upload.Name).ToLowerInvariant();
        var mode = type switch
        {
            ClimateAssetImports.Photo when FileVerification.MediaType(upload.Name, bytes) is "image/png" or "image/jpeg" or "image/webp" => "foto",
            ClimateAssetImports.Pdf when FileVerification.MediaType(upload.Name, bytes) == "application/pdf" => "pdf",
            ClimateAssetImports.Audio when IsAudio(extension, bytes) => "audio",
            _ => throw new InvalidData("Confira o formato do material. Use imagem PNG, JPEG, WebP, PDF ou áudio WAV, MP3, M4A, OGG e WebM conforme o tipo escolhido.")
        };
        if (!await verification.CleanAsync(bytes, ct)) throw new InvalidData("O arquivo não passou pela verificação.");
        await LocalReaders.WaitAsync(ct);
        DirectoryInfo? directory = null;
        string? file = null;
        try
        {
            directory = Directory.CreateTempSubdirectory("tonni-leitura-");
            file = Path.Combine(directory.FullName, "material" + extension);
            await File.WriteAllBytesAsync(file, bytes, ct);
            return await RunAsync(mode, file, directory.FullName, ct);
        }
        finally
        {
            try
            {
                if (file is not null) File.Delete(file);
                directory?.Delete();
            }
            finally { LocalReaders.Release(); }
        }
    }

    private async Task<string> RunAsync(string mode, string file, string workingDirectory, CancellationToken ct)
    {
        var start = new ProcessStartInfo(python!) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var value in new[] { "-I", "-B", "-X", "utf8", script, mode, file, whisperModel ?? "" }) start.ArgumentList.Add(value);
        start.Environment["HF_HUB_OFFLINE"] = "1";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(105));
        Process process;
        try { process = Process.Start(start) ?? throw new ExternalUnavailable(Unavailable); }
        catch (Win32Exception) { throw new ExternalUnavailable(Unavailable); }
        using (process)
        {
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                await errors;
                if (process.ExitCode != 0) throw new ExternalUnavailable(Unavailable);
                using var result = JsonDocument.Parse(await output);
                if (result.RootElement.TryGetProperty("erro", out var error))
                    throw new InvalidData(error.GetString() ?? "Confira o material enviado.");
                return CompanyService.Text(result.RootElement.GetProperty("texto").GetString(), "Texto reconhecido", ClimateImportSource.TextLimit);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { throw new InvalidData("O tempo de leitura terminou. Envie um material menor ou use texto."); }
            catch (JsonException) { throw new ExternalUnavailable(Unavailable); }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); }
                    catch (Exception error) when (error is InvalidOperationException or TimeoutException or Win32Exception) { }
                }
            }
        }
    }

    private static bool Exists(string? path) => Path.IsPathFullyQualified(path ?? "") && File.Exists(path);
    private static bool IsAudio(string extension, ReadOnlySpan<byte> data) => extension switch
    {
        ".wav" => data.Length >= 12 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WAVE"u8),
        ".ogg" => data.StartsWith("OggS"u8),
        ".mp3" => data.StartsWith("ID3"u8) || data.Length > 2 && data[0] == 0xff && (data[1] & 0xe0) == 0xe0,
        ".m4a" => data.Length >= 12 && data.Slice(4, 4).SequenceEqual("ftyp"u8),
        ".webm" => data.StartsWith(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 }),
        _ => false
    };
}
