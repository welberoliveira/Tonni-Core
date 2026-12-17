using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public OfficeBoard? InvoiceBoard {get;private set;}
    public bool InvoiceXmlReady {get;private set;}
    private void PrepareOfficeInvoice(ExpansionDetail note)
    {
        var servicesTax=services.GetRequiredService<NfseTransport>();
        var goods=services.GetRequiredService<NfeTransport>();
        InvoiceXmlReady=note.Fields.GetValueOrDefault("tipo") switch {
            "NFS-e"=>System.IO.File.Exists(servicesTax.Material(Company,Branch).DpsXsd),
            "NF-e"=>goods.Material(Company,Branch).Configured,
            _=>false
        };
    }

    private async Task<IActionResult> LoadInvoiceBoardAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        var args=Request.Query;
        string F(string name)=>args[name].ToString().Trim();
        var panel=InvoiceBoard=await directory.OfficeBoardAsync(F("mes"),F("empresa"),F("emitente"),F("situacao"),
            F("q"),F("ambiente"),F("pendentes")=="1",F("carteira"),ct);
        if(F("saida")=="csv")
            return File(TableCsv.Export(OfficeBill.Columns,panel.Notes.Select(n=>n.Cells)),"text/csv; charset=utf-8","notas.csv");
        if(F("saida")=="contador")
        {
            if(panel.Profile=="" || panel.Month=="")throw new InvalidData("Selecione um mês e um emitente para preparar os documentos.");
            var sent=panel.Notes.Where(n=>n.State is "Emitida" or "Cancelada").ToArray();
            if(sent.Length==0 || sent.Select(n=>n.Email).Distinct().Count()!=1 || sent.Select(n=>n.ReplyTo).Distinct().Count()!=1)
                throw new InvalidData("Confira se há notas emitidas ou canceladas com o mesmo contador e remetente na seleção.");
            var subject="Notas de "+panel.Month+" · "+sent[0].Environment;
            return InvoiceEmail(sent[0].Email,sent[0].ReplyTo,subject,"Resumo para conferência do contador. Os retornos foram informados pelo escritório.",
                TableCsv.Export(OfficeBill.Columns,sent.Select(n=>n.Cells)));
        }
        return Page();
    }

    public async Task<IActionResult> OnGetMensagemNotaAsync(string resource,Guid id,string destino,CancellationToken ct)
    {
        if(resource!=OfficeInvoices.Notes || destino is not ("cliente" or "contador"))return NotFound();
        var note=await services.GetRequiredService<ExpansionDirectory>().ReadAsync(resource,id,ct);
        if(note.Record.Archived || note.Record.State is not ("Emitida" or "Cancelada"))return NotFound();
        var d=note.Fields;
        var conf=ExpansionDirectory.FrozenIssuer(d);
        var receiver=destino=="cliente"?d.GetValueOrDefault("emailConferido"):conf.GetValueOrDefault("contador");
        var title=$"{d["tipo"]} {d["numero"]} · {d["ambiente"]} · {note.Record.State}";
        var content=$"{d["emissor"]} · CNPJ {d["cnpjEmissor"]}\r\nDestinatário: {d["destinatario"]}\r\n"+
            $"Data: {d["emitidaEm"]}\r\nValor: R$ {d["valor"]}\r\nReferência informada: {d.GetValueOrDefault("cancelamento")??d["protocolo"]}"+
            "\r\nResumo do registro do escritório. Solicite o documento oficial ao emitente.";
        return InvoiceEmail(receiver,conf.GetValueOrDefault("remetente"),title,content,null);
    }

    private FileContentResult InvoiceEmail(string? recipient,string? replyTo,string title,string message,byte[]? csv)
    {
        static string Email(string? address)
        {
            if(string.IsNullOrEmpty(address) || address.Any(c=>c<'!' || c>'~') || !MailAddress.TryCreate(address,out var mail)
                || mail.Address!=address)throw new InvalidData("Confira o endereço de e-mail cadastrado na conferência da nota.");
            return address;
        }
        var boundary="tonni-"+Guid.NewGuid().ToString("N");
        var body=new StringBuilder("X-Unsent: 1\r\nTo: ").Append(Email(recipient)).Append("\r\n");
        if(!string.IsNullOrEmpty(replyTo))body.Append("Reply-To: ").Append(Email(replyTo)).Append("\r\n");
        body.Append("Subject: =?UTF-8?B?").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(title)))
            .Append("?=\r\nMIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"").Append(boundary).Append("\"\r\n\r\n");
        void Part(string headers,byte[] data)=>body.Append("--").Append(boundary).Append("\r\nContent-Type: ").Append(headers)
            .Append("\r\nContent-Transfer-Encoding: base64\r\n\r\n")
            .Append(Convert.ToBase64String(data,Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
        Part("text/plain; charset=utf-8",Encoding.UTF8.GetBytes(message));
        if(csv!=null)Part("text/csv; charset=utf-8\r\nContent-Disposition: attachment; filename=\"notas.csv\"",csv);
        body.Append("--").Append(boundary).Append("--\r\n");
        Response.Headers.CacheControl="no-store";
        return File(Encoding.UTF8.GetBytes(body.ToString()),"message/rfc822","conferencia-notas.eml");
    }

    public async Task<IActionResult> OnPostTesteFiscalAsync(string resource,Guid id,Guid company,Guid branch,int version,
        Guid operation,IFormFile? arquivo,string? senhaCertificado,CancellationToken ct)
    {
        if(resource is not (OfficeInvoices.Issuers or OfficeInvoices.Notes))return NotFound();
        if(company!=Company || branch!=Branch)throw new ConcurrentEdit("A filial mudou. Abra novamente o registro.");
        var directory=services.GetRequiredService<ExpansionDirectory>();
        directory.Resolve(resource);
        var cert=resource==OfficeInvoices.Issuers;
        if(arquivo==null || arquivo.Length<1 || arquivo.Length>(cert?262144:NfseXml.Limit))
            throw new InvalidData("Informe um arquivo válido dentro do limite exibido.");
        var bytes=new byte[checked((int)arquivo.Length)];
        using(var stream=arquivo.OpenReadStream())await stream.ReadExactlyAsync(bytes,ct);
        if(cert)
        {
            var result=await directory.TestOfficeCertificateAsync(id,bytes,senhaCertificado??"",ct);
            TempData["ExpansionNotice"]=$"Chave verificada em memória. Validade até {result.Expiration:dd/MM/yyyy}. SHA-256 final {result.Fingerprint[^12..]}. Nenhum certificado foi instalado.";
        }
        else
        {
            await directory.CheckOfficeXmlAsync(id,new(operation,version,[]),new("xml",arquivo.FileName,bytes),
                services.GetRequiredService<NfseTransport>(),services.GetRequiredService<NfeTransport>(),ct);
            TempData["ExpansionNotice"]="XML de homologação conferido. Sem transmissão ao emissor.";
        }
        return LocalRedirect(Request.PathBase+"/gestao/"+resource+"/"+id);
    }
}
