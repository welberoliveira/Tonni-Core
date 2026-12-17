using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record BackupCandidate(Guid Id,string Name,string Resource,string Receipt);
public sealed record OfficeBackupReview(DateTimeOffset Created,int Records,int Attachments,BackupCandidate[] Candidates);
public sealed partial class ExpansionDirectory
{
    private sealed record OfficeArchive(DateTimeOffset Created,ExpansionRecord[] Records,ExpansionFile[] Files);
    private sealed record OfficeReceipt(Guid Id,int Version,string Kind,string Digest,DateTimeOffset Expires,Guid User);
    private static readonly string[] Restorable=["empresas","terceiros","catalogo-contabil","contas-bancarias","centros"];
    private const int MaxOfficeFile=3*1024*1024;
    private IDataProtector OfficeProtector(IDataProtectionProvider keys,string purpose)
    {
        if(Slug!="contabilidade")throw new MissingRecord();
        Resolve("copias-contabeis");
        access.Require(Permission.Operations);
        access.Require(Permission.Clients);
        return keys.CreateProtector("tonni.contabilidade.v1",access.CompanyId.ToString(),access.BranchId.ToString(),purpose);
    }

    // Um arquivo por filial, sem senhas, credenciais de convite ou instruções SQL.
    public async Task<byte[]> DownloadOfficeAsync(IDataProtectionProvider keys,CancellationToken ct)
    {
        var protector=OfficeProtector(keys,"backup");
        var eligible=Module.Resources.Where(x=>x.Create && MayRead(x,Slug,access.Unit))
            .Select(x=>x.Kind).Distinct().ToArray();
        var scope=db.ExpansionRecords.AsNoTracking().Where(x=>x.CompanyId==access.CompanyId && x.BranchId==access.BranchId
            && !x.Archived && eligible.Contains(x.Kind));
        var files=db.ExpansionFiles.AsNoTracking().Where(x=>x.CompanyId==access.CompanyId && x.BranchId==access.BranchId
            && scope.Any(row=>row.Id==x.RecordId));
        if(await scope.CountAsync(ct)>10000 || await files.SumAsync(f=>(long)f.Content.Length,ct)>12*1024*1024)
            throw new InvalidData("Volume acima do limite da cópia local. Use a rotina de backup do servidor.");
        var list=await scope.ToArrayAsync(ct);
        foreach(var invite in list.Where(x=>x.Kind==AccountingInvitations.Key))
        {
            var f=Read(invite);
            f.Remove("chavePortal");
            invite.Data=JsonSerializer.Serialize(f);
        }
        var copy=new OfficeArchive(DateTimeOffset.UtcNow,list,await files.ToArrayAsync(ct));
        using var stream=new MemoryStream();
        await using(var zip=new BrotliStream(stream,CompressionLevel.Fastest,true))
            await JsonSerializer.SerializeAsync(zip,copy,cancellationToken:ct);
        var bytes=protector.Protect(stream.ToArray());
        if(bytes.Length>MaxOfficeFile)throw new InvalidData("A cópia excede 3 MB. Use a rotina de backup do servidor.");
        return bytes;
    }

    private static string OfficeDigest(ExpansionRecord row)=>Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new{row.Name,row.State,Fields=Read(row).OrderBy(x=>x.Key,StringComparer.Ordinal)})));

    public async Task<OfficeBackupReview> InspectOfficeAsync(byte[] bytes,IDataProtectionProvider keys,CancellationToken ct)
    {
        var protector=OfficeProtector(keys,"backup");
        if(bytes.Length is 0 or >MaxOfficeFile)throw new InvalidData("Selecione uma cópia Tonni de até 3 MB.");
        OfficeArchive copy;
        try
        {
            using var stream=new MemoryStream(protector.Unprotect(bytes),false);
            await using var decoded=new BrotliStream(stream,CompressionMode.Decompress);
            copy=await JsonSerializer.DeserializeAsync<OfficeArchive>(decoded,cancellationToken:ct)??throw new InvalidData("Arquivo vazio.");
        }
        catch(Exception e) when(e is CryptographicException or InvalidDataException or JsonException)
        {
            throw new InvalidData("Arquivo inválido, alterado ou pertencente a outra filial.");
        }
        var receipt=OfficeProtector(keys,"recuperar");
        var catalog=copy.Records.Where(x=>Restorable.Contains(x.Kind)).ToDictionary(x=>x.Id);
        var archived=await db.ExpansionRecords.AsNoTracking().Where(r=>r.CompanyId==access.CompanyId && r.BranchId==access.BranchId
            && r.Archived && Restorable.Contains(r.Kind)).ToArrayAsync(ct);
        var candidates=archived.Where(r=>catalog.TryGetValue(r.Id,out var saved) && saved.Kind==r.Kind &&
            r.Version==saved.Version+1 && OfficeDigest(r)==OfficeDigest(saved)).Select(r=>
            new BackupCandidate(r.Id,r.Name,Resolve(r.Kind).Label,receipt.Protect(JsonSerializer.Serialize(
                new OfficeReceipt(r.Id,r.Version,r.Kind,OfficeDigest(r),DateTimeOffset.UtcNow.AddMinutes(10),access.User.Id))))).ToArray();
        return new(copy.Created,copy.Records.Length,copy.Files.Length,candidates);
    }

    public async Task<Guid> RecoverOfficeAsync(string proof,IDataProtectionProvider keys,CancellationToken ct)
    {
        var receipt=OfficeProtector(keys,"recuperar");
        OfficeReceipt target;
        try{ target=JsonSerializer.Deserialize<OfficeReceipt>(receipt.Unprotect(proof))??throw new InvalidData("Confira a prévia."); }
        catch(CryptographicException){throw new InvalidData("Reabra a cópia nesta filial.");}
        if(target.User!=access.User.Id || target.Expires<DateTimeOffset.UtcNow || !Restorable.Contains(target.Kind))throw new AccessDenied();
        Resolve(target.Kind);
        if(db.Database.CurrentTransaction==null || !await DbScope.LockActiveBranchAsync(db,access.CompanyId,access.BranchId,ct))
            throw new AccessDenied();
        var row=await Scope(target.Kind).SingleOrDefaultAsync(r=>r.Id==target.Id && r.Archived,ct)??throw new ConcurrentEdit();
        if(row.Version!=target.Version || OfficeDigest(row)!=target.Digest)throw new ConcurrentEdit();
        var fields=Read(row);
        var resource=Resolve(row.Kind);
        await ValidateAsync(resource.Fields,fields,ct);
        if(row.Kind=="empresas")
        {
            var active=await Scope("empresas").AsNoTracking().Where(x=>!x.Archived).ToArrayAsync(ct);
            var cnpj=string.Concat(fields["cnpj"].Where(char.IsAsciiDigit));
            if(active.Any(x=>string.Concat(Read(x)["cnpj"].Where(char.IsAsciiDigit))==cnpj))
                throw new InvalidData("Há um cadastro ativo com este CNPJ.");
        }
        await new ExpansionWorkflow(this).OnSaveAsync(resource,row,fields,false,ct);
        row.Archived=false;
        Write(row,fields,true);
        RecordLinkedEvent(row,"Restaurar cadastro da cópia");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }
}
