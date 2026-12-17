using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ContactInput(Guid ClientId, string? Name, string? JobTitle, string? Email, string? Phone,
    string? PreferredChannel, int Version = 0, string? ContactType = null, string? Tags = null, bool? Favorite = null);
public sealed record ContactListFilter(string? Type, string? Tag, bool FavoritesOnly);
public sealed record ContactArchiveTarget(Guid Id, int Version);
public sealed record AddressInput(Guid ClientId, string? Name, string? PostalCode, string? Street, string? Number,
    string? District, string? City, string? State, int Version = 0, string? PestType = null, string? Complement = null);
public sealed record DirectoryRow<T> where T : IClientDirectoryEntry
{
    public required T Entry { get; init; }
    public required string Client { get; init; }
    public bool ClientActive { get; init; }
}

public sealed class ClientDirectory(TonniDb db, Access access, AccessService audit)
{
    public static IReadOnlyList<string> Channels { get; } = ["E-mail", "Telefone"];
    public const string WhatsApp = "WhatsApp";
    public static IReadOnlyList<string> ContactTypes { get; } = ["Pessoa", "Empresa"];
    public bool SstContacts => db.ProductSlug == "sst";
    public bool MayManage => access.CanAccessClients(db.ProductSlug, manage: true);
    public IReadOnlyList<string> ContactChannels => db.ProductSlug is "sst" or "climatizacao" or "extintores" or "locacao"
        ? ["E-mail", "Telefone", WhatsApp] : Channels;
    public static IReadOnlyList<string> States { get; } = ["AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS",
        "MG", "PA", "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO"];

    private IQueryable<ClientUnit> Units => db.ClientUnits.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<T> Entries<T>() where T : class, IClientDirectoryEntry => db.Set<T>()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public async Task<IReadOnlyList<ClientOption>> OptionsAsync(bool includeArchived, CancellationToken ct)
    {
        access.RequireClients(db.ProductSlug);
        return await (from unit in Units.AsNoTracking()
            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
            where includeArchived || unit.Active
            orderby client.Name, unit.Id
            select new ClientOption(unit.Id, client.Name)).ToListAsync(ct);
    }

    public Task<IReadOnlyList<DirectoryRow<T>>> ListAsync<T>(Guid? client, string? search, bool archived, int offset, int count,
        CancellationToken ct) where T : class, IClientDirectoryEntry => ListFilteredAsync<T>(client, search, archived, offset, count, null, ct);

    public Task<IReadOnlyList<DirectoryRow<ClientContact>>> ContactsAsync(Guid? client, string? search, bool archived, int offset, int count,
        ContactListFilter filter, CancellationToken ct)
    {
        if (!SstContacts) return ListAsync<ClientContact>(client, search, archived, offset, count, ct);
        var type = ContactType(filter.Type);
        var tag = CompanyService.Text(filter.Tag, "Marcador", 35, false);
        var marker = $", {tag}, ";
        return ListFilteredAsync<ClientContact>(client, search, archived, offset, count, query =>
        {
            if (type is not null) query = query.Where(row => row.Entry.ContactType == type);
            if (tag.Length > 0) query = query.Where(row => row.Entry.Tags != null && (", " + row.Entry.Tags + ", ").Contains(marker));
            if (filter.FavoritesOnly) query = query.Where(row => row.Entry.Favorite);
            return query;
        }, ct);
    }

    private async Task<IReadOnlyList<DirectoryRow<T>>> ListFilteredAsync<T>(Guid? client, string? search, bool archived, int offset, int count,
        Func<IQueryable<DirectoryRow<T>>, IQueryable<DirectoryRow<T>>>? filter, CancellationToken ct) where T : class, IClientDirectoryEntry
    {
        access.RequireClients(db.ProductSlug);
        if (client.HasValue && !await Units.AnyAsync(row => row.Id == client.Value, ct)) throw new MissingRecord();
        var query = Rows<T>().Where(row => (row.Entry.Active && row.ClientActive) != archived);
        if (client.HasValue) query = query.Where(row => row.Entry.ClientUnitId == client.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 150);
            query = query.Where(row => row.Entry.Name.Contains(term) || row.Client.Contains(term));
        }
        if (filter is not null) query = filter(query);
        var rows = await query.OrderBy(row => row.Entry.Name).ThenBy(row => row.Entry.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(count, 1, 100)).ToListAsync(ct);
        await LogAsync<T>(client ?? access.BranchId, "listar", ct);
        return rows;
    }

    public async Task<IReadOnlyList<ClientAddress>> ActiveAddressesAsync(Guid client, CancellationToken ct)
    {
        access.RequireClients(db.ProductSlug);
        await RequireActiveClientAsync(client, ct);
        var addresses = await Entries<ClientAddress>().AsNoTracking().Where(row => row.ClientUnitId == client && row.Active)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct);
        await LogAsync<ClientAddress>(client, "listar", ct);
        return addresses;
    }

    public async Task<DirectoryRow<T>> GetAsync<T>(Guid id, CancellationToken ct) where T : class, IClientDirectoryEntry
    {
        access.RequireClients(db.ProductSlug);
        var row = await Rows<T>().SingleOrDefaultAsync(item => item.Entry.Id == id, ct) ?? throw new MissingRecord();
        await LogAsync<T>(id, "consultar", ct);
        return row;
    }

    public Task<Guid> SaveContactAsync(Guid? id, ContactInput input, CancellationToken ct) =>
        SaveAsync<ClientContact>(id, input.ClientId, input.Name, input.Version, row =>
        {
            row.JobTitle = CompanyService.Text(input.JobTitle, "Função", 100, false);
            row.Email = CompanyService.Email(input.Email, false);
            row.Phone = CompanyService.Text(input.Phone, "Telefone", 30, false);
            if (row.Phone.Length > 0 && (row.Phone.Count(char.IsAsciiDigit) is < 8 or > 15
                || row.Phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '+' or '-' or '(' or ')' or '.'))))
                throw new InvalidData("Informe um telefone válido com 8 a 15 dígitos.");
            row.PreferredChannel = CompanyService.Text(input.PreferredChannel, "Canal preferido", 12, false);
            if (row.PreferredChannel != "" && !ContactChannels.Contains(row.PreferredChannel)) throw new InvalidData("Selecione um canal válido.");
            if (row.PreferredChannel == "E-mail" && row.Email == "" || row.PreferredChannel == "Telefone" && row.Phone == "")
                throw new InvalidData("Preencha o contato correspondente ao canal preferido.");
            if (row.PreferredChannel == WhatsApp && WhatsAppPhone(row.Phone) is null)
                throw new InvalidData("Informe um telefone com DDD ou código internacional para usar o WhatsApp.");
            if (SstContacts)
            {
                if (input.ContactType is not null) row.ContactType = ContactType(input.ContactType);
                if (input.Tags is not null) row.Tags = NormalizeTags(input.Tags);
                if (input.Favorite is bool favorite) row.Favorite = favorite;
                if (!id.HasValue) row.RegisteredAt = DateTimeOffset.UtcNow;
            }
        }, ct);

    public async Task<int> ArchiveContactsAsync(ContactArchiveTarget[]? selected, CancellationToken ct)
    {
        if (!SstContacts) throw new MissingRecord();
        await LockAsync(ct);
        if (selected is not { Length: >= 1 and <= 25 } || selected.Any(item => item is null || item.Id == Guid.Empty || item.Version < 1)
            || selected.Select(item => item.Id).Distinct().Count() != selected.Length)
            throw new InvalidData("Selecione de 1 a 25 contatos da página.");
        var versions = selected.ToDictionary(item => item.Id, item => item.Version);
        var ids = versions.Keys.ToArray();
        var rows = await Entries<ClientContact>().Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        if (rows.Length != ids.Length) throw new MissingRecord();
        if (rows.Any(row => !row.Active || row.Version != versions[row.Id]))
            throw new ConcurrentEdit("A seleção mudou. Atualize a lista e confira os contatos.");
        foreach (var client in rows.Select(row => row.ClientUnitId).Distinct()) await RequireActiveClientAsync(client, ct);
        foreach (var row in rows)
        {
            row.Active = false;
            row.Version++;
            audit.Log(row.Id, "cliente.contato_arquivar");
        }
        await db.SaveChangesAsync(ct);
        return rows.Length;
    }

    public static string? WhatsAppPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (phone.StartsWith('+')) return digits.Length is >= 10 and <= 15 && digits[0] != '0' ? digits : null;
        if (digits.Length is 10 or 11 && digits[0] != '0') return "55" + digits;
        return digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal) ? digits : null;
    }

    private static string? ContactType(string? input)
    {
        var type = CompanyService.Text(input, "Tipo de contato", 12, false);
        if (type == "") return null;
        if (!ContactTypes.Contains(type)) throw new InvalidData("Selecione um tipo de contato válido.");
        return type;
    }

    private static string? NormalizeTags(string input)
    {
        var text = CompanyService.Text(input, "Marcadores", 300, false);
        var tags = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (tags.Length > 8 || tags.Any(tag => tag.Length > 35 || tag.Any(char.IsControl)))
            throw new InvalidData("Informe até oito marcadores de até 35 caracteres separados por vírgula.");
        return tags.Length == 0 ? null : string.Join(", ", tags);
    }

    public Task<Guid> SaveAddressAsync(Guid? id, AddressInput input, CancellationToken ct) =>
        SaveAsync<ClientAddress>(id, input.ClientId, input.Name, input.Version, row =>
        {
            WriteAddress(row, input, db.ProductSlug == "seguranca", db.ProductSlug == "climatizacao");
            if (input.PestType is { } type && db.ProductSlug == "dedetizacao")
                row.PestType = PestPlaces.ValidateType(type);
        }, ct);

    internal static void WriteAddress(ClientAddress row, AddressInput input, bool security, bool climate = false)
    {
        row.PostalCode = NormalizePostalCode(input.PostalCode);
        row.Street = CompanyService.Text(input.Street, "Logradouro", 150, required: !climate);
        row.Number = CompanyService.Text(input.Number, "Número", 20, required: !climate);
        row.District = CompanyService.Text(input.District, "Bairro", 100, false);
        row.City = CompanyService.Text(input.City, "Cidade", 100, required: !climate);
        row.State = CompanyService.Text(input.State, "UF", 2, false).ToUpperInvariant();
        if ((!climate || row.State.Length > 0) && !States.Contains(row.State)) throw new InvalidData("Selecione uma UF válida.");
        if ((security || climate) && input.Complement is not null)
        {
            var complement = CompanyService.Text(input.Complement, "Complemento", 100, false);
            row.Complement = complement.Length > 0 ? complement : null;
        }
    }

    public async Task SetActiveAsync<T>(Guid id, bool active, int version, CancellationToken ct) where T : class, IClientDirectoryEntry
    {
        await LockAsync(ct);
        var row = await FindAsync<T>(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active) await RequireActiveClientAsync(row.ClientUnitId, ct);
        else if (row is ClientAddress && db.ProductSlug == "dedetizacao" && await db.PestAssets.AnyAsync(asset => asset.CompanyId == access.CompanyId
            && asset.BranchId == access.BranchId && asset.AddressId == id && asset.Active, ct))
            throw new InvalidData("Arquive os cadastros ativos de manejo deste endereço primeiro.");
        row.Active = active;
        row.Version++;
        await LogAsync<T>(id, active ? "restaurar" : "arquivar", ct);
    }

    internal static string NormalizePostalCode(string? input)
    {
        var cep = CompanyService.Text(input, "CEP", 9, false);
        if (cep.Length == 9 && cep[5] == '-') cep = cep.Remove(5, 1);
        if (cep.Length > 0 && (cep.Length != 8 || !cep.All(char.IsAsciiDigit))) throw new InvalidData("Informe um CEP de 8 dígitos.");
        return cep.Length == 8 ? cep.Insert(5, "-") : "";
    }

    private IQueryable<DirectoryRow<T>> Rows<T>() where T : class, IClientDirectoryEntry =>
        from entry in Entries<T>().AsNoTracking()
        join unit in Units.AsNoTracking() on entry.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        select new DirectoryRow<T> { Entry = entry, Client = client.Name, ClientActive = unit.Active };

    private async Task<Guid> SaveAsync<T>(Guid? id, Guid client, string? name, int version, Action<T> setFields, CancellationToken ct)
        where T : class, IClientDirectoryEntry, new()
    {
        await LockAsync(ct);
        var row = id.HasValue ? await FindAsync<T>(id.Value, ct) : new T { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o registro antes de editar.");
        if (id.HasValue && row.ClientUnitId != client)
        {
            await RequireActiveClientAsync(row.ClientUnitId, ct);
            if (row is ClientAddress && db.ProductSlug == "dedetizacao" && await db.PestAssets.AnyAsync(asset => asset.CompanyId == access.CompanyId
                && asset.BranchId == access.BranchId && asset.AddressId == id, ct))
                throw new InvalidData("O endereço está vinculado ao histórico de manejo do cliente.");
        }
        await RequireActiveClientAsync(client, ct);
        row.ClientUnitId = client;
        row.Name = CompanyService.Text(name, typeof(T) == typeof(ClientContact) ? "Nome" : "Nome do local", 150);
        setFields(row);
        if (id.HasValue) row.Version++;
        else db.Add(row);
        await LogAsync<T>(row.Id, id.HasValue ? "editar" : "criar", ct);
        return row.Id;
    }

    private async Task<T> FindAsync<T>(Guid id, CancellationToken ct) where T : class, IClientDirectoryEntry =>
        await Entries<T>().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task RequireActiveClientAsync(Guid id, CancellationToken ct)
    {
        if (!await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, id, ct))
            throw new InvalidData("Selecione um cliente ativo nesta filial.");
    }

    public void RequireManagement() => access.RequireClients(db.ProductSlug, manage: true);

    private async Task LockAsync(CancellationToken ct)
    {
        RequireManagement();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task LogAsync<T>(Guid id, string verb, CancellationToken ct) where T : IClientDirectoryEntry
    {
        var type = typeof(T) == typeof(ClientContact) ? "contato" : "endereco";
        audit.Log(id, $"cliente.{type}_{verb}");
        await db.SaveChangesAsync(ct);
    }
}
