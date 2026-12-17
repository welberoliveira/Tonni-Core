using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopEmployeesApi
{
    private sealed record WaterEmployeeInput(Guid Operation, int Version, string? Name, string? Job, string? Phone = null,
        string? Email = null, string? Cpf = null, bool RemoveCpf = false, decimal? Commission = null, bool SetCommission = false,
        Guid? Account = null, bool Active = true)
    {
        public WorkshopEmployeeInput ToStaff() => new(Operation, Version, Name, Job, Phone: Phone, Email: Email, Cpf: Cpf,
            RemoveCpf: RemoveCpf, SetCommission: SetCommission || Commission.HasValue, Commission: Commission, Account: Account, Active: Active);
    }

    private sealed record WaterEmployeeRow(Guid Id, string Code, string Name, string Job, string Phone, string? Email,
        string? CpfEnding, decimal? Commission, Guid? Account, Guid? Membership, string? User, string AccessStatus,
        bool InvitationPending, bool Active, int Version);
    private sealed record WaterEmployeePage(IReadOnlyList<WaterEmployeeRow> Rows, bool More, int Total);

    public static void MapWorkshopEmployeesApi(this WebApplication app, bool workshop)
    {
        var api = app.MapGroup("/api/v1" + WorkshopEmployees.Path).RequireAuthorization();
        api.MapGet("/usuarios-disponiveis", (WorkshopEmployees service, Guid? funcionario, CancellationToken ct) =>
            service.AvailableAccountsAsync(funcionario, ct));
        if (workshop)
        {
            api.MapGet("", (WorkshopEmployees service, string? q, string? cidade, string? situacao, bool? tecnicos, int? p, CancellationToken ct) =>
                service.BrowseAsync(q, cidade, situacao, tecnicos == true, p ?? 1, ct));
            api.MapGet("/{id:guid}", (WorkshopEmployees service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
            api.MapPost("", (WorkshopEmployees service, WorkshopEmployeeInput input, HttpRequest request, CancellationToken ct) =>
                CreateAsync(service, input, request, ct));
            api.MapPut("/{id:guid}", (WorkshopEmployees service, Guid id, WorkshopEmployeeInput input, CancellationToken ct) =>
                UpdateAsync(service, id, input, ct));

            var sellers = app.MapGroup("/api/v1" + WorkshopEmployees.SellerPath).RequireAuthorization();
            sellers.MapGet("", (WorkshopEmployees service, string? q, string? cidade, string? situacao, string? ordenar, int? p, CancellationToken ct) =>
                service.BrowseAsync(q, cidade, situacao, false, p ?? 1, ct, true, ordenar));
            sellers.MapGet("/{id:guid}", (WorkshopEmployees service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct, true));
        }
        else
        {
            api.MapGet("", async (WorkshopEmployees service, string? q, string? situacao, int? p, CancellationToken ct) =>
            {
                var page = await service.BrowseAsync(q, null, situacao, false, p ?? 1, ct);
                return new WaterEmployeePage(page.Rows.Select(WaterRow).ToArray(), page.More, page.Total);
            });
            api.MapGet("/{id:guid}", async (WorkshopEmployees service, Guid id, CancellationToken ct) =>
                WaterRow(await service.ReadAsync(id, ct)));
            api.MapPost("", (WorkshopEmployees service, WaterEmployeeInput input, HttpRequest request, CancellationToken ct) =>
                CreateAsync(service, input.ToStaff(), request, ct));
            api.MapPut("/{id:guid}", (WorkshopEmployees service, Guid id, WaterEmployeeInput input, CancellationToken ct) =>
                UpdateAsync(service, id, input.ToStaff(), ct));
        }
    }

    private static WaterEmployeeRow WaterRow(WorkshopEmployeeRow row) => new(row.Id, row.Code, row.Name, row.Job, row.Phone, row.Email,
        row.CpfEnding, row.Commission, row.Account, row.Membership, row.User, row.AccessStatus, row.InvitationPending, row.Active, row.Version);

    private static async Task<IResult> CreateAsync(WorkshopEmployees service, WorkshopEmployeeInput input, HttpRequest request, CancellationToken ct)
    {
        var id = await service.SaveAsync(null, input, ct);
        return Results.Created($"{request.PathBase}/api/v1{WorkshopEmployees.Path}/{id:D}", new { id });
    }

    private static async Task<IResult> UpdateAsync(WorkshopEmployees service, Guid id, WorkshopEmployeeInput input, CancellationToken ct)
    {
        await service.SaveAsync(id, input, ct);
        return Results.NoContent();
    }
}
