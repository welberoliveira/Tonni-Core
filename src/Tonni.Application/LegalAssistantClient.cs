using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Tonni.Application;

public sealed record LegalTurn(string Question,string Answer);
public sealed record LegalFile(string Extension,string Type,byte[] Content);

public interface ILegalReader
{
    bool Ready { get; }
    Task<string> ReadAsync(LegalFile file,bool audio,CancellationToken ct);
    Task<string> AnswerAsync(string question,string context,LegalTurn[] previous,CancellationToken ct);
}

// Ferramenta interna sem serviço HTTP. Em cada solicitação o processo recebe os dados
// pela entrada padrão, termina e descarta o contexto. A linha de comando só contém caminhos.
public sealed class LocalLegalReader : ILegalReader
{
    private readonly string? python;
    private readonly string? models;
    private readonly string script=Path.Combine(AppContext.BaseDirectory,"advocacia-assistente","consultas.py");
    private static readonly SemaphoreSlim Queue=new(1,1);
    private static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    public bool Ready=>python!=null && models!=null;

    public LocalLegalReader(string? directory)
    {
        if(string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) ||
            directory.StartsWith(@"\\",StringComparison.Ordinal) || directory.StartsWith("//",StringComparison.Ordinal))return;
        var executable=Path.Combine(directory,"venv",OperatingSystem.IsWindows()?"Scripts/python.exe":"bin/python");
        var folder=Path.Combine(directory,"models");
        if(File.Exists(executable) && File.Exists(script) && File.Exists(Path.Combine(folder,"texto.gguf"))
            && File.Exists(Path.Combine(folder,"voz","model.bin")))
        {
            python=executable;
            models=folder;
        }
    }

    public Task<string> ReadAsync(LegalFile file,bool audio,CancellationToken ct)=>
        RunAsync(new{mode=audio?"audio":"read",file},ct);

    public Task<string> AnswerAsync(string question,string context,LegalTurn[] previous,CancellationToken ct)=>
        RunAsync(new{mode="chat",question,context,previous},ct);

    private sealed record Response(string? Text,string? Error);

    private async Task<string> RunAsync(object input,CancellationToken ct)
    {
        const string unavailable="O leitor local não concluiu o processamento. Tente novamente ou confira a instalação dos modelos.";
        if(!Ready)throw new ExternalUnavailable(unavailable);
        if(!await Queue.WaitAsync(TimeSpan.FromSeconds(3),ct))throw new ExternalUnavailable("O leitor local está ocupado. Tente novamente.");
        try
        {
            var start=new ProcessStartInfo(python!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
                StandardInputEncoding=new UTF8Encoding(false),WorkingDirectory=AppContext.BaseDirectory};
            start.Environment.Clear();
            foreach(var name in new[]{"SystemRoot","WINDIR","TEMP","TMP","TMPDIR","HOME","USERPROFILE","LOCALAPPDATA"})
                if(Environment.GetEnvironmentVariable(name) is {} value)start.Environment[name]=value;
            start.Environment["HF_HUB_OFFLINE"]="1";
            start.Environment["HF_HUB_DISABLE_TELEMETRY"]="1";
            start.Environment["OMP_NUM_THREADS"]="3";
            start.Environment["OPENBLAS_NUM_THREADS"]="2";
            foreach(var arg in new[]{"-I","-B",script,models!})start.ArgumentList.Add(arg);
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(90));
            using var child=Process.Start(start)??throw new ExternalUnavailable(unavailable);
            try
            {
                var token=deadline.Token;
                var stdout=child.StandardOutput.ReadToEndAsync(token);
                var stderr=child.StandardError.BaseStream.CopyToAsync(Stream.Null,token);
                await JsonSerializer.SerializeAsync(child.StandardInput.BaseStream,input,Web,token);
                child.StandardInput.Close();
                await child.WaitForExitAsync(token);
                await stderr;
                var output=await stdout;
                if(child.ExitCode!=0 || output.Length>64000)throw new ExternalUnavailable(unavailable);
                var reply=JsonSerializer.Deserialize<Response>(output,Web);
                if(reply?.Error is {Length:>0 and <300} error)throw new InvalidData(error);
                return reply?.Text is {Length:>0 and <=8000} text ? text : throw new ExternalUnavailable(unavailable);
            }
            finally
            {
                if(!child.HasExited)
                {
                    child.Kill(true);
                    await child.WaitForExitAsync(CancellationToken.None);
                }
            }
        }
        catch(Exception ex) when(ex is IOException or System.ComponentModel.Win32Exception or JsonException or InvalidOperationException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {throw new ExternalUnavailable(unavailable);}
        finally { Queue.Release(); }
    }
}
