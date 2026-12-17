using System.Security.Cryptography;
using System.Text.Json;
using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace Tonni.Worker;

public static class ObjectArchive
{
    private sealed record Entry(string Key, string Type, string File, string Sha256);

    public static async Task RunAsync(bool restore, CancellationToken ct)
    {
        var (api, bucket) = Open();
        using (api)
        {
            var directory = Path.GetFullPath(Need("TONNI_ARCHIVE_DIRECTORY"));
            if (restore) await ImportAsync(api, bucket, directory, ct);
            else await ExportAsync(api, bucket, directory, ct);
        }
    }

    internal static (AmazonS3Client Api, string Bucket) Open(string? expectedBucket = null)
    {
        var endpoint = Need("TONNI_ARCHIVE_S3_ENDPOINT");
        var bucket = Need("TONNI_ARCHIVE_S3_BUCKET");
        if (expectedBucket is not null && bucket != expectedBucket)
            throw new InvalidOperationException($"O bucket deste segmento deve ser {expectedBucket}.");
        var api = new AmazonS3Client(new BasicAWSCredentials(Need("TONNI_ARCHIVE_S3_KEY"), Need("TONNI_ARCHIVE_S3_SECRET")),
            new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1",
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED });
        return (api, bucket);
    }

    internal static async Task ImportAsync(IAmazonS3 api, string bucket, string directory, CancellationToken ct)
    {
        var entries = await ReadAndVerifyAsync(directory, ct);
        try
        {
            var existing = await api.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, MaxKeys = 1 }, ct);
            if (existing.S3Objects?.Count > 0 || existing.IsTruncated == true)
                throw new InvalidOperationException("Use um bucket vazio para restaurar os arquivos.");
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            await api.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, ct);
        }
        foreach (var item in entries)
        {
            await using var file = File.OpenRead(Path.Join(directory, item.File));
            await api.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = item.Key, InputStream = file,
                ContentType = item.Type, UseChunkEncoding = false, IfNoneMatch = "*" }, ct);
            using var uploaded = await api.GetObjectAsync(bucket, item.Key, ct);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(uploaded.ResponseStream, ct));
            if (digest != item.Sha256 || !string.Equals(uploaded.Headers.ContentType, item.Type, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O arquivo privado restaurado diverge do backup.");
        }
        Console.WriteLine($"Arquivos restaurados: {entries.Length}.");
    }

    internal static async Task ExportAsync(IAmazonS3 api, string bucket, string directory, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any()) throw new InvalidOperationException("Escolha uma pasta vazia para o backup.");
        var result = new List<Entry>();
        var list = new ListObjectsV2Request { BucketName = bucket };
        do
        {
            var page = await api.ListObjectsV2Async(list, ct);
            foreach (var item in page.S3Objects ?? [])
            {
                var key = item.Key;
                var filename = Filename(key);
                using var response = await api.GetObjectAsync(bucket, key, ct);
                var path = Path.Join(directory, filename);
                await using (var file = new FileStream(path, FileMode.CreateNew))
                    await response.ResponseStream.CopyToAsync(file, ct);
                result.Add(new Entry(key, response.Headers.ContentType ?? "application/octet-stream", filename, await HashFileAsync(path, ct)));
            }
            list.ContinuationToken = page.NextContinuationToken;
        }
        while (list.ContinuationToken is { Length: > 0 });
        await File.WriteAllTextAsync(Path.Join(directory, "manifest.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions {WriteIndented = true}), ct);
        Console.WriteLine($"Arquivos no backup: {result.Count}.");
    }

    internal static async Task VerifyAsync(string directory, CancellationToken ct) => _ = await ReadAndVerifyAsync(directory, ct);

    private static async Task<Entry[]> ReadAndVerifyAsync(string directory, CancellationToken ct)
    {
        var entries = JsonSerializer.Deserialize<Entry[]>(await File.ReadAllTextAsync(Path.Join(directory, "manifest.json"), ct))
            ?? throw new InvalidDataException("Manifesto dos arquivos privados inválido.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (string.IsNullOrEmpty(entry.Key) || !keys.Add(entry.Key) || entry.File != Filename(entry.Key))
                throw new InvalidDataException("Arquivo privado inválido ou repetido no manifesto.");
            if (await HashFileAsync(Path.Join(directory, entry.File), ct) != entry.Sha256)
                throw new InvalidDataException("Arquivo privado corrompido no backup.");
        }
        return entries;
    }

    internal static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("O pacote deve conter arquivos comuns.");
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }

    internal static string Need(string setting) => Environment.GetEnvironmentVariable(setting) is { Length: > 0 } value
        ? value : throw new InvalidOperationException("Configure " + setting + ".");

    private static string Filename(string key) => Digest(System.Text.Encoding.UTF8.GetBytes(key)) + ".bin";
    private static string Digest(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
}
