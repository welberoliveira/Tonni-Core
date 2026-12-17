using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public static partial class AccountingInvitations
{
    private static async Task<byte[]> DownloadXmlAsync(TonniDb db,ExpansionRecord link,string company,string cnpj,
        IQueryable<ExpansionRecord> scope,string month,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(month)) throw new InvalidData("Indique o mês dos documentos.");
        month=FiscalBooks.Month(month);
        var docs=(await scope.AsNoTracking().Where(x=>x.Kind=="fiscal" && x.Data.Contains(month) &&
            x.Data.Contains(company) && x.Data.Contains("chaveNfe")).ToListAsync(ct))
            .Select(x=>(x.Id,Data:Read(x))).Where(x=>x.Data.GetValueOrDefault("empresa")==company &&
                x.Data.GetValueOrDefault("cnpjNfe")==cnpj && x.Data["data"].StartsWith(month+"-",StringComparison.Ordinal) &&
                NfeXml.ValidKey(x.Data.GetValueOrDefault("chaveNfe")??"")).ToDictionary(x=>x.Id,x=>x.Data);
        if(docs.Count==0) throw new InvalidData("Não há XMLs compartilhados nessa competência.");
        var ids=docs.Keys.ToArray();
        var files=db.ExpansionFiles.IgnoreQueryFilters().AsNoTracking().Where(f=>f.CompanyId==link.CompanyId &&
            f.BranchId==link.BranchId && f.Field=="xml" && ids.Contains(f.RecordId));
        var seen=new HashSet<Guid>();
        using var zip=new MemoryStream();
        using (var archive=new ZipArchive(zip,ZipArchiveMode.Create,true))
        {
            await foreach (var file in files.OrderBy(f=>f.RecordId).AsAsyncEnumerable().WithCancellation(ct))
            {
                var values=docs[file.RecordId];
                if(!seen.Add(file.RecordId) || Convert.ToHexString(SHA256.HashData(file.Content))!=values.GetValueOrDefault("hashNfe"))
                    throw new InvalidData("O conjunto de XMLs diverge dos originais. Solicite a revisão do escritório.");
                var entry=archive.CreateEntry(values["chaveNfe"]+".xml",CompressionLevel.Fastest);
                await using var stream=entry.Open();
                await stream.WriteAsync(file.Content,ct);
                if(zip.Length>48*1024*1024) throw new InvalidData("O arquivo ultrapassa 48 MB. Solicite os documentos ao escritório.");
            }
        }
        if(seen.Count!=docs.Count) throw new InvalidData("O conjunto de XMLs está incompleto. Solicite a revisão do escritório.");
        db.ExpansionEvents.Add(new ExpansionEvent{CompanyId=link.CompanyId,BranchId=link.BranchId,AuthorId=Guid.Empty,
            RecordId=link.Id,OperationId=Guid.NewGuid(),Action="Portal · baixar "+docs.Count+" XML(s) de "+month,
            State=link.State,RecordVersion=link.Version,Fingerprint="",Created=DateTimeOffset.UtcNow});
        await db.SaveChangesAsync(ct);
        return zip.ToArray();
    }
}
