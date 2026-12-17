using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OfficeCertificate(string Fingerprint,DateTimeOffset Expiration);

public sealed partial class ExpansionDirectory
{
    // A prova é local. Nem o PFX nem a senha fazem parte de um ExpansionInput, anexo ou evento.
    public async Task<OfficeCertificate> TestOfficeCertificateAsync(Guid issuer,byte[] pfx,string password,CancellationToken ct)
    {
        try
        {
            Resolve(OfficeInvoices.Issuers);
            await GetAsync(OfficeInvoices.Issuers,issuer,ct);
            if(pfx.Length is <1 or >262144 || password.Length>512)
                throw new InvalidData("Selecione um certificado PKCS#12 de até 256 KiB.");
            using var cert=X509CertificateLoader.LoadPkcs12(pfx,password,X509KeyStorageFlags.EphemeralKeySet);
            var now=DateTime.UtcNow;
            if(!cert.HasPrivateKey || now<cert.NotBefore.ToUniversalTime() || now>=cert.NotAfter.ToUniversalTime())
                throw new InvalidData("Confira a validade e a presença da chave privada no certificado.");
            using var key=cert.GetRSAPrivateKey();
            using var pub=cert.GetRSAPublicKey();
            var sample=RandomNumberGenerator.GetBytes(32);
            if(key==null || pub==null || !pub.VerifyData(sample,key.SignData(sample,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1),
                    HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                throw new InvalidData("Confira a chave RSA do certificado.");
            return new(cert.GetCertHashString(HashAlgorithmName.SHA256),cert.NotAfter.ToUniversalTime());
        }
        catch(CryptographicException) {throw new InvalidData("Não foi possível abrir o certificado. Confira o arquivo e a senha.");}
        finally {CryptographicOperations.ZeroMemory(pfx);}
    }

    public async Task CheckOfficeXmlAsync(Guid id,ExpansionInput input,ExpansionUpload file,
        NfseTransport services,NfeTransport goods,CancellationToken ct)
    {
        var resource=Resolve(OfficeInvoices.Notes);
        await PrepareWriteAsync(resource,input,ct);
        const string action="conferir-xml-nota";
        if(file.Content.Length is <1 or >NfseXml.Limit || !file.Name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Selecione o XML assinado de homologação.");
        var fingerprint=Fingerprint(action,resource.Key,id,input,[file]);
        if(await ReplayAsync(input.Operation,fingerprint,ct) is not null)return;
        var row=await GetAsync(resource.Kind,id,ct);
        if(row.Version!=input.Version)throw new ConcurrentEdit();
        var data=Read(row);
        if(row.State!="Conferida" || data["ambiente"]!="Homologação" || data["tipo"] is not ("NFS-e" or "NF-e"))
            throw new InvalidData("Confira a prévia de uma NF-e ou NFS-e em homologação antes de enviar o XML.");
        await new ExpansionWorkflow(this).RecheckOfficeNoteAsync(data,ct);
        var profile=Read(await GetAsync(OfficeInvoices.Issuers,Guid.Parse(data["emitente"]),ct));
        var owner=new FiscalIssuerView(data["emissor"],data["cnpjEmissor"],profile.GetValueOrDefault("municipal",""),
            profile["municipio"],profile.GetValueOrDefault("endereco",""),profile.GetValueOrDefault("cep","").Replace("-",""),0);
        var day=DateOnly.ParseExact(data["data"],"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var net=OfficeInvoices.Amount(data,"valor");
        var discount=OfficeInvoices.Amount(data,"desconto");
        if(!await files.CleanAsync(file.Content,ct))throw new InvalidData("A verificação recusou o XML.");
        string identifier;
        if(data["tipo"]=="NFS-e")
        {
            var service=new NfseService(profile["codigoServico"],data["descricao"],owner);
            var item=new FiscalItem(OfficeInvoices.Notes,row.Name,day,data["destinatario"],data["documentoCliente"],
                data["descricao"],1,net+discount,0,net,null,day,Discount:discount);
            var snapshot=new FiscalSnapshot("NFS-e",FiscalDocuments.Sandbox,owner.Name,access.Unit.Branch,owner.Municipality,owner.Cnpj,item,service);
            var material=services.Material(access.CompanyId,access.BranchId);
            identifier=NfseXml.ValidateDps(file.Content,snapshot,material.DpsXsd);
        }
        else
        {
            var material=goods.Material(access.CompanyId,access.BranchId);
            if(!material.Configured || material.StateRegistration!=profile["ie"])
                throw new InvalidData("Configure o XSD, o certificado e a inscrição estadual de homologação da filial em MG.");
            var source=new NfeSource(owner,data["documentoCliente"],day,OfficeInvoices.Amount(data,"frete"),discount,net,OfficeInvoices.Items(data));
            var nfe=NfeXml.Validate(file.Content,source,profile["ie"],material.Fingerprint!,material.Schema("nfe"));
            identifier=nfe.Key;
            if(identifier.Substring(22,3)!=data["serie"].PadLeft(3,'0'))
                throw new InvalidData("A série do XML diverge do estabelecimento selecionado.");
        }
        if(await Scope(resource.Kind).AnyAsync(r=>r.Id!=id && !r.Archived && r.Data.Contains(identifier),ct))
            throw new InvalidData("O identificador do XML já está vinculado a outra nota.");
        data["xmlId"]=identifier;
        data["xmlHash"]=Convert.ToHexString(SHA256.HashData(file.Content));
        row.State=data["situacao"]="XML conferido";
        Write(row,data,true);
        RecordEvent(row,action,input.Operation,fingerprint);
        await db.SaveChangesAsync(ct);
    }
}
