using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalOpeningInput(RentalQuoteInput Quote, string? AgreedSubtotal, DateOnly? DueOn, string? AcceptedBy,
    string? Contract, string? Delivery, DateOnly? DeliveryDay, TimeOnly? DeliveryTime, Guid? DeliveryResponsible, string? Receiver,
    bool Confirmed = false, string? Proof = null);

public sealed record RentalOpeningTerms(decimal? AgreedSubtotal, DateOnly DueOn, string AcceptedBy, string? Contract, string Delivery,
    DateOnly? DeliveryDay, TimeOnly? DeliveryTime, Guid? DeliveryResponsible, string? Receiver);

public sealed record RentalOpeningPreview(RentalQuoteSnapshot Price, IReadOnlyList<string> Conflicts, string Proof);

public sealed record RentalOpeningResult(Guid Quote, Guid Order, string Number, string? NextStage, bool PendingApproval,
    Guid? Delivery, bool Delivered);

public sealed class RentalOpening(TonniDb db, Access access, AccessService audit, RentalQuotes quotes, RentalDeliveries deliveries, WorkService work)
{
    public const string Unscheduled = "nao-agendada";
    public const string Scheduled = "agendada";
    public const string Delivered = "entregue";

    private sealed record Prepared(RentalQuoteInput Quote, RentalOpeningTerms Terms);

    private static Prepared Normalize(RentalOpeningInput input)
    {
        if (input.Quote is null || input.Quote.Order.HasValue || input.Quote.Operation == Guid.Empty)
            throw new InvalidData("Identifique os dados da nova locação.");
        var quote = RentalQuotes.Normalize(input.Quote with { Version = 0, PricingProof = null });
        if (input.DueOn is not { Year: >= 2000 and <= 2100 } due)
            throw new InvalidData("Informe o vencimento combinado.");
        var accepted = CompanyService.Text(input.AcceptedBy, "Responsável pelo aceite", 150);
        var contract = CompanyService.Text(input.Contract, "Referência do contrato", 150, false);
        var amount = RentalPricing.OptionalMoney(input.AgreedSubtotal, "Valor da locação");
        if (amount is <= 0) throw new InvalidData("Informe um valor combinado maior que zero.");
        var mode = input.Delivery switch
        {
            null or "" or Unscheduled => Unscheduled,
            Scheduled => Scheduled,
            Delivered => Delivered,
            _ => throw new InvalidData("Informe uma situação de entrega válida.")
        };
        if (mode == Unscheduled) return new(quote, new(amount, due, accepted, contract, mode, null, null, null, null));
        if (input.DeliveryDay is not DateOnly day || day < quote.From!.Value || day >= quote.Until!.Value
            || input.DeliveryTime is not TimeOnly time || input.DeliveryResponsible is not Guid responsible || responsible == Guid.Empty)
            throw new InvalidData("Informe data, hora e responsável pela entrega dentro do período de locação.");
        var receiver = mode == Delivered ? CompanyService.Text(input.Receiver, "Quem recebeu", 150) : null;
        return new(quote, new(amount, due, accepted, contract, mode, day, new TimeOnly(time.Hour, time.Minute), responsible, receiver));
    }

    private async Task<RentalOpeningPreview> PreviewAsync(Prepared prepared, CancellationToken ct)
    {
        var terms = prepared.Terms;
        if (terms.DeliveryDay is { } day && terms.DeliveryTime is { } time)
        {
            if (terms.Delivery == Scheduled && day < RentalAvailability.Today)
                throw new InvalidData("Agende a entrega a partir de hoje.");
            if (terms.Delivery == Delivered && ClimateAgenda.At(day, time) > DateTimeOffset.UtcNow)
                throw new InvalidData("Informe o momento em que a entrega ocorreu.");
            if (!(await deliveries.PeopleAsync(ct)).Any(person => person.Account == terms.DeliveryResponsible))
                throw new InvalidData("Selecione um responsável ativo da filial.");
        }
        var quote = await quotes.PreviewOpeningAsync(prepared.Quote, terms, ct);
        return new(quote.Snapshot, quote.Conflicts, RentalPricing.Hash(new { prepared, quote.Snapshot }));
    }

    public Task<RentalOpeningPreview> PreviewAsync(RentalOpeningInput input, CancellationToken ct)
    {
        quotes.Require(manage: true);
        return PreviewAsync(Normalize(input), ct);
    }

    public async Task<RentalOpeningResult> CreateAsync(RentalOpeningInput input, CancellationToken ct)
    {
        quotes.Require(manage: true);
        if (!input.Confirmed || string.IsNullOrWhiteSpace(input.Proof))
            throw new InvalidData("Confira a prévia e confirme o aceite do cliente.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var prepared = Normalize(input);
        var quoteId = prepared.Quote.Operation;
        var existing = await db.RentalQuotes.AsNoTracking().SingleOrDefaultAsync(row =>
            row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Id == quoteId, ct);
        if (existing is not null)
        {
            await quotes.SaveOpeningAsync(prepared.Quote, prepared.Terms, ct);
            if (existing.OrderId is not Guid order) throw new ConcurrentEdit("Consulte o orçamento que já foi registrado.");
            return await OutcomeAsync(quoteId, order, ct);
        }

        var preview = await PreviewAsync(prepared, ct);
        if (preview.Proof != input.Proof) throw new ConcurrentEdit("Os dados mudaram. Confira uma nova prévia antes de abrir a locação.");
        if (preview.Conflicts.Count > 0) throw new ConcurrentEdit(preview.Conflicts[0]);

        await quotes.SaveOpeningAsync(prepared.Quote with { PricingProof = RentalPricing.Hash(preview.Price) }, prepared.Terms, ct);
        await quotes.ChangeAsync(quoteId, new(1, "aprovar", prepared.Terms.AcceptedBy, "Aceite registrado na abertura da locação."), ct);
        var conversion = await quotes.ConvertAsync(quoteId, 2, ct);
        var current = await work.GetAsync(conversion.Order, false, ct);
        var contract = new Dictionary<string, string?>
        {
            ["contrato"] = string.IsNullOrEmpty(prepared.Terms.Contract) ? current.Order.Number : prepared.Terms.Contract,
            ["responsavel"] = prepared.Terms.AcceptedBy
        };
        if (CanApply(current, "contratos", contract))
        {
            await work.AdvanceAsync(conversion.Order, new(Guid.NewGuid(), current.Order.Version, "contratos", contract), false, ct);
            current = await work.GetAsync(conversion.Order, false, ct);
        }

        var terms = prepared.Terms;
        if (current.Next?.Key == RentalDeliveries.StageKey && current.Approvals?.Any(row => row.Pending) != true && terms.DeliveryDay is { } day)
        {
            if (terms.Delivery == Scheduled)
                await deliveries.SaveAsync(null, new(quoteId, conversion.Order, prepared.Quote.Site, day, terms.DeliveryTime,
                    terms.DeliveryResponsible!.Value), ct);
            else
            {
                var received = new Dictionary<string, string?>
                {
                    ["tipo"] = RentalDeliveries.SiteDelivery, ["data"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["recebedor"] = terms.Receiver
                };
                if (CanApply(current, RentalDeliveries.StageKey, received))
                    await work.AdvanceAsync(conversion.Order, new(Guid.NewGuid(), current.Order.Version, RentalDeliveries.StageKey, received), false, ct);
            }
        }
        audit.Log(conversion.Order, "locacao.abertura_assistida");
        await db.SaveChangesAsync(ct);
        return await OutcomeAsync(quoteId, conversion.Order, ct);
    }

    private static bool CanApply(WorkView view, string key, IReadOnlyDictionary<string, string?> fields) =>
        view.CanAdvance && view.Next is { } stage && stage.Key == key && !stage.PhotoRequired && !stage.SignatureRequired
        && stage.Fields.All(field => !field.Required || field.Calculated || fields.ContainsKey(field.Key));

    private async Task<RentalOpeningResult> OutcomeAsync(Guid quote, Guid order, CancellationToken ct)
    {
        var current = await work.GetAsync(order, false, ct);
        var delivery = await RentalDeliveries.ForOrder(db, current.Order).AsNoTracking()
            .Select(row => new { row.Id, row.CompletedEventId }).SingleOrDefaultAsync(ct);
        return new(quote, order, current.Order.Number, current.Next?.Key, current.Approvals?.Any(row => row.Pending) == true,
            delivery?.Id, delivery?.CompletedEventId.HasValue == true);
    }
}
