using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Tonni.Web.Pages;

namespace Tonni.Web;

internal sealed record RentalQuoteClientDraft(Guid? Quote, string Form, string Back, RentalQuoteFormModel.Fields Fields)
{
    internal string Resume(Guid token) => QueryHelpers.AddQueryString(Form, RentalQuoteClientDrafts.Parameter, token.ToString("D"));
}

public sealed class RentalQuoteClientDrafts(LocalFormDrafts store, Access access, RentalQuotes quotes, TonniDb db)
{
    public const string Parameter = "rascunhoOrcamento";

    internal Guid Save(RentalQuoteClientDraft draft)
    {
        Require();
        var fields = draft.Fields;
        if (draft.Form.Length > 4096 || draft.Back.Length > 4096 || fields.Title is { Length: > 150 }
            || fields.Site is { Length: > 300 } || fields.Notes is { Length: > 1000 }
            || fields.Freight is { Length: > 16 } || fields.Discount is { Length: > 16 }
            || fields.DiscountMode is { Length: > 20 } || fields.PricingProof is { Length: > 64 }
            || fields.Assets.Length > 20)
            throw new InvalidData("Confira os campos e a quantidade de equipamentos antes de cadastrar o cliente.");
        return store.Save(access, draft with { Fields = fields with { Assets = fields.Assets.ToArray() } }, 32 * 1024);
    }

    internal RentalQuoteClientDraft Read(Guid token)
    {
        Require();
        return store.Read<RentalQuoteClientDraft>(access, token) ?? throw new MissingRecord();
    }

    internal async Task<RentalQuoteClientDraft> ClientSourceAsync(Guid token, bool saving, CancellationToken ct)
    {
        var draft = Read(token);
        if (draft.Quote is Guid id)
        {
            if (saving && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            CheckEditable((await quotes.ReadAsync(id, ct)).Record, draft.Fields.Version);
        }
        return draft;
    }

    internal string SelectClient(RentalQuoteClientDraft draft, Guid client)
    {
        var updated = draft with { Fields = draft.Fields with { Client = client } };
        return updated.Resume(Save(updated));
    }

    internal static void CheckEditable(RentalQuote? quote, int version)
    {
        if (quote is null ? version != 0 : quote.Version != version || quote.Archived
            || quote.State != RentalQuotes.Draft || quote.OrderId.HasValue)
            throw new ConcurrentEdit("O orçamento mudou. Abra a versão atual antes de cadastrar outro cliente.");
    }

    private void Require()
    {
        quotes.Require();
        access.RequireClients("locacao", manage: true);
    }
}
