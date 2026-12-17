using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record ExpansionControl(ExpansionField Field, string Name, string? Value,
    IReadOnlyList<ExpansionOption> Options, bool HasAttachment = false, bool InGrid = false);

public sealed class ExpansionEditModel(IServiceProvider services) : PageModel
{
    public ExpansionResource Resource { get; private set; } = null!;
    public ExpansionDetail? Detail { get; private set; }
    public Guid Company => services.GetRequiredService<Access>().CompanyId;
    public Guid Branch => services.GetRequiredService<Access>().BranchId;
    public string? Query { get; private set; }
    public int? ListPage { get; private set; }
    public IReadOnlyList<WaveOrderLine> WaveOrders { get; private set; } = [];
    public QueryString ListQuery => ExpansionForms.KeepNetwork(ExpansionForms.ListQuery(Query,ListPage),Resource.Key,Request);
    private readonly Dictionary<ExpansionField, IReadOnlyList<ExpansionOption>> options = [];
    private readonly Dictionary<string,string> defaults = [];

    public IActionResult OnGetModeloCarteira(string resource)
    {
        if(resource!=AccountingInvitations.Import || services.GetService<Product>()?.Slug!="contabilidade")return NotFound();
        services.GetRequiredService<ExpansionDirectory>().Resolve(resource);
        return File(System.Text.Encoding.UTF8.GetBytes("\uFEFFnome;cnpj;email;regime\r\n"),"text/csv; charset=utf-8","modelo-carteira.csv");
    }

    public FreightForm? FreightChoices {get;private set;}
    private string? copiedCargo;
    public OfficeOptions? InvoiceOptions {get;private set;}
    public OpticalAddress[] Addresses { get;private set; }=[];
    public AccountingCandidate[] SettlementOptions {get;private set;}=[];
    public async Task<IActionResult> OnGetAsync(string resource, Guid? id, string? q, int? p, CancellationToken ct)
    {
        if (services.GetService<ExpansionDirectory>() is not { } directory) return NotFound();
        Resource = directory.Resolve(resource);
        if (!Resource.Create) return NotFound();
        if(directory.Module.Slug=="logistica" && ExpansionResource.FreightResource(resource))
        {
            Response.Headers.CacheControl="private, no-store";
            FreightChoices=await directory.FreightChoicesAsync(resource,ct);
            if(id is null)
            {
                defaults["ambiente"]="Homologação";
                defaults["serie"]="1";
                defaults["ultimo"]="0";
                defaults["ano"]=DateTime.Today.Year.ToString();
                defaults["tipo"]=defaults["servico"]="Normal";
                defaults["tomador"]="Remetente";
                defaults["modelo"]="57";
                defaults["modal"]="Rodoviário";
                defaults["operacao"]="Frete para terceiros";
                defaults["unidade"]="kg";
                defaults["transportador"]="Não se aplica";
                if(resource is FreightDocuments.Cte or FreightDocuments.Manifest && Guid.TryParse(Request.Query["duplicar"],out var copyId))
                {
                    var original=await directory.ReadAsync(resource,copyId,ct);
                    if(original.Record.Archived)return NotFound();
                    foreach(var field in Resource.Fields.Where(f=>!f.Calculated && f.Key!="entrega"))
                        if(original.Fields.TryGetValue(field.Key,out var val))defaults[field.Key]=val;
                    defaults["nome"]=("Cópia · "+original.Record.Name)[..Math.Min(240,original.Record.Name.Length+8)];
                    copiedCargo=original.Fields.GetValueOrDefault("documentosCarga");
                }
                else if(FreightChoices.Profiles.FirstOrDefault(item=>item.Id==Request.Query["perfil"].ToString()) is { } profile)
                    defaults["perfilFiscal"]=profile.Id;
                defaults["data"]=DateTime.Today.ToString("yyyy-MM-dd");
            }
        }
        if(OfficeInvoices.Supports(resource))
        {
            Response.Headers.CacheControl="private, no-store";
            InvoiceOptions=await directory.OfficeOptionsAsync(ct);
            if(id is null)
            {
                defaults["data"]=DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
                defaults["tipo"]=Request.Query["tipo"]=="NF-e"?"NF-e":"NFS-e";
                defaults["ambiente"]=defaults["modo"]="Homologação";
                if(Guid.TryParse(Request.Query["emitente"],out var officeId) && InvoiceOptions.Issuers.FirstOrDefault(o=>o.Id==officeId) is { } issuer)
                {
                    defaults["emitente"]=issuer.Id.ToString();
                    if(issuer.Owner!=null)defaults["empresa"]=issuer.Owner;
                }
                if(Guid.TryParse(Request.Query["empresa"],out var firmId) && InvoiceOptions.Companies.FirstOrDefault(c=>c.Id==firmId) is { } firm
                    && resource==OfficeInvoices.Issuers)
                {
                    defaults["nome"]=firm.Name;
                    defaults["cnpj"]=firm.Document;
                    defaults["municipal"]=firm.Municipal??"";
                    defaults["regime"]=firm.Regime??"";
                }
            }
        }
        if(resource==OpticalSetup.Key && directory.Module.Slug=="oticas")
        {
            Addresses=await OpticalSetup.AddressesAsync(directory,ct);
            if(id is null)defaults["nome"]=services.GetRequiredService<Access>().Unit.Branch;
        }
        if(directory.Module.Slug=="contabilidade")
        {
            if(resource=="encontros")SettlementOptions=await directory.SettlementChoicesAsync(ct);
            if(!id.HasValue)
            {
                if(Guid.TryParse(Request.Query["empresa"],out var selected))defaults["empresa"]=selected.ToString();
                if(resource=="mensagens-contabeis" && Guid.TryParse(Request.Query["convite"],out var link))defaults["convite"]=link.ToString();
                if(resource=="empresas")defaults["regime"]=(await OfficePreferences.LoadAsync(directory,ct)).Regime;
                if(resource=="financeiro" && Request.Query["origem"]=="Adiantamento")defaults["origem"]="Adiantamento";
                if(resource is "convites-contabeis" or "importar-carteira")
                {
                    defaults["destino"]=Request.Query["destino"]=="Contador"?"Contador":"Empresa cliente";
                    defaults["validade"]=DateTime.Today.AddDays(14).ToString("yyyy-MM-dd");
                    if(resource=="convites-contabeis" && defaults["destino"]=="Contador")
                        foreach(var right in new[]{"consulta","nfe","nfce","nfse","cancelar"})defaults[right]="true";
                }
                if(resource=="preferencias-contabeis")
                {
                    defaults["status"]="Ativo";defaults["dataPadrao"]="DD/MM/AAAA";defaults["casas"]="2";
                    defaults["regime"]="Simples Nacional";defaults["itens"]="25";
                }
            }
        }
        if(id is null && directory.Module.Slug=="recarga")
        {
            if(ChargingOffice.Filtered(resource))
            {
                defaults["status"]="Ativo";
                defaults["perfil"]="Todos";
                defaults["ordem"]="10";
                defaults["minutos"]="30";
                defaults["taxa"]=defaults["fator"]="0";
                defaults["idioma"]="Português";
            }
            if(resource=="sessoes" && Request.Query["modo"].ToString() is "dinheiro" or "email")
                defaults["pagamento"]=Request.Query["modo"]=="email"?"Manual por e-mail":"Manual em dinheiro";
            if(resource=="carteira" && Guid.TryParse(Request.Query["canalRede"],out var channel))
            {
                defaults["canalRede"]=channel.ToString();
                defaults["tipo"]="Pré-pagamento confirmado";
                defaults["valor"]=Request.Query["valor"].ToString();
            }
        }
        if(id is null && services.GetRequiredService<Product>().Slug=="advocacia")
        {
            defaults["status"]=resource=="projetos"?"Em andamento":"Ativo";
            defaults["data"]=defaults["inicio"]=DateTime.Today.ToString("yyyy-MM-dd");
            defaults["competencia"]=DateTime.Today.ToString("yyyy-MM");
            defaults["validadeDias"]="7";
            defaults["etapa"]="Triagem";
            defaults["situacao"]="Ativo";
            foreach(var reference in Resource.Fields.Where(field=>field.Kind=="reference"))
                if(Guid.TryParse(Request.Query[reference.Key],out var value))defaults[reference.Key]=value.ToString();
        }
        if(id is null && resource==OpticalTracking.Key)
        {
            defaults["status"]="Ativo";
            defaults["modo"]="Manual";
            defaults["etapa"]=OpticalTracking.Steps[0];
            defaults["validade"]=DateTime.Today.AddDays(30).ToString("yyyy-MM-dd");
            if(Guid.TryParse(Request.Query["os"],out var orderId))
            {
                var order=await directory.ReadAsync("ordens-servico",orderId,ct);
                if(order.Record.Archived || order.Record.State=="Cancelada") return NotFound();
                if(await OpticalTracking.FindAsync(directory,orderId,ct) is Guid trackingId)
                    return LocalRedirect(Request.PathBase+"/gestao/acompanhamento/"+trackingId);
                defaults["os"]=orderId.ToString();
                defaults["cliente"]=order.Fields["cliente"];
                defaults["nome"]="Óculos de grau";
                defaults["modo"]="Pela ordem de serviço";
                defaults["etapa"]=OpticalTracking.Step(order.Record.State);
                defaults["previsao"]=order.Fields.GetValueOrDefault("prazo")??"";
            }
        }
        if(id is null && resource=="agenda" && services.GetRequiredService<Product>().Slug=="oticas")
        {
            if(Guid.TryParse(Request.Query["responsavel"],out var person)) defaults["responsavel"]=person.ToString();
            if(DateTime.TryParseExact(Request.Query["inicio"],"yyyy-MM-dd'T'HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,out var start)) defaults["inicio"]=start.ToString("yyyy-MM-dd'T'HH:mm");
            defaults["duracao"]=int.TryParse(Request.Query["duracao"],out var length) && length is >=5 and <=480?length.ToString():"30";
            defaults["status"]="Agendada";
        }
        if (id is null && services.GetRequiredService<Product>().Slug=="logistica")
        {
            if(resource is "servicos-oficina" or "locais-frota" or "motivos-frota") defaults["status"]="Ativo";
            if(LogisticsOrders.IsOrder(resource))
            {
                defaults["entrada"]=DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm");
                defaults["prioridade"]="Normal";
                defaults["tipo"]="Particular";
                defaults["pagamento"]="Fatura mensal";
                defaults["operacao"]="Serviço";
                if(resource=="ordens-transporte" && Guid.TryParse(Request.Query["viagem"],out var tripId))
                {
                    var route=await directory.ReadAsync("viagens",tripId,ct);
                    defaults["viagem"]=tripId.ToString();
                    defaults["nome"]="Transporte · "+route.Record.Name;
                    foreach(var sourceKey in new[]{"origem","destino"})
                        if(route.Fields.TryGetValue(sourceKey,out var place)) defaults[sourceKey]=place;
                }
                if(resource=="ordens-oficina" && Guid.TryParse(Request.Query["veiculo"],out var carId))
                {
                    var car=await directory.ReadAsync("frota",carId,ct);
                    defaults["veiculo"]=carId.ToString();
                    defaults["nome"]="Oficina · "+car.Record.Name;
                    defaults["kmEntrada"]=car.Fields["km"];
                }
            }
            if(resource=="cotacoes") defaults["data"]=DateTime.Today.ToString("yyyy-MM-dd");
            if(ExpansionResource.TeamResource(resource))
            {
                defaults["status"]="Ativo";
                if(resource is "avaliacoes-equipe" or "vales-frota") defaults["data"]=DateTime.Today.ToString("yyyy-MM-dd");
                foreach(var key in new[]{"colaborador","fatura","regra"})
                    if(Guid.TryParse(Request.Query[key],out var item)) defaults[key]=item.ToString();
                if(resource=="comissoes-frota" && int.TryParse(Request.Query["parcela"],out var index)
                    && Guid.TryParse(Request.Query["fatura"],out var billId))
                {
                    var bill=await directory.ReadAsync("faturas-transporte",billId,ct);
                    var payments=TransportPayment.Read(bill.Fields);
                    if(bill.Record.Archived || index<0 || index>=payments.Count || payments[index].Reversal!=null)
                        throw new InvalidData("Esta baixa não está disponível para cálculo de comissão.");
                    defaults["referencia"]=payments[index].Reference;
                }
                if(resource=="acertos-equipe")
                {
                    defaults["inicio"]=DateTime.Today.ToString("yyyy-MM-01");
                    defaults["fim"]=DateTime.Today.ToString("yyyy-MM-dd");
                    if(DateOnly.TryParseExact(Request.Query["inicio"],"yyyy-MM-dd",out var start)
                        && DateOnly.TryParseExact(Request.Query["fim"],"yyyy-MM-dd",out var end) && end>=start)
                    {
                        defaults["inicio"]=start.ToString("yyyy-MM-dd");
                        defaults["fim"]=end.ToString("yyyy-MM-dd");
                    }
                }
            }
            if(resource is "tabelas-frete" or "modelos-rota" or "regras-armazenagem") defaults["status"]="Ativo";
            if(resource=="faturas-transporte" && Guid.TryParse(Request.Query["depositante"],out var customer))
            {
                var client=await directory.ReadAsync("depositantes",customer,ct);
                if(client.Record.Archived) return NotFound();
                defaults["depositante"]=customer.ToString();
                defaults["competencia"]=Request.Query["competencia"].ToString();
                defaults["nome"]="Fatura · "+client.Record.Name+" · "+defaults["competencia"];
            }
            if(resource is "cotacoes" or "faturamento")
            {
                var key=resource=="cotacoes"?"tabela":"regra";
                if(Guid.TryParse(Request.Query[key],out var rateId))
                {
                    var rate=await directory.ReadAsync(key=="regra"?"regras-armazenagem":"tabelas-frete",rateId,ct);
                    if(rate.Record.Archived || rate.Record.State!="Ativo") return NotFound();
                    defaults[key]=rateId.ToString();
                    foreach(var field in new[]{"depositante","origem","destino","uf","ibge","regiao"})
                        if(rate.Fields.TryGetValue(field,out var value)) defaults[field]=value;
                }
            }
        }
        if (id is null && services.GetRequiredService<Product>().Slug=="oticas" && resource=="vendas" &&
            Guid.TryParse(Request.Query["produto"],out var productId))
        {
            var product=await directory.ReadAsync("produtos",productId,ct);
            if (product.Record.Archived || product.Fields.GetValueOrDefault("status",product.Record.State)!="Ativo" ||
                product.Fields.GetValueOrDefault("somenteOs")=="true") return NotFound();
            defaults["produto"]=productId.ToString();
            defaults["quantidade"]="1";
            defaults["nome"]="Venda · "+product.Record.Name;
        }
        if (id is null && services.GetRequiredService<Product>().Slug=="logistica" && resource is "viagens" or "checklists")
        {
            var trip=resource=="viagens";
            var key=trip?"reserva":"viagem";
            if (Guid.TryParse(Request.Query[key],out var source))
            {
                var detail=await directory.ReadAsync(trip?"reservas-frota":"viagens",source,ct);
                if (detail.Record.Archived) return NotFound();
                defaults[key]=source.ToString();
                string[] fields=trip?["veiculo","condutor","data","hora","fim","ate","motivo","destino"]:["veiculo","condutor"];
                foreach(var field in fields)
                    if (detail.Fields.TryGetValue(field,out var seed)) defaults[field]=seed;
            }
        }
        Query = q;
        ListPage = p;
        if (id.HasValue)
        {
            Detail = await directory.ReadAsync(resource, id.Value, ct);
            if (!directory.MayManage(Resource, Detail.Record)) throw new InvalidData("A situação do registro impede a edição.");
            if (Resource.Key == "ondas") WaveOrders = (await ExpansionPickingWaves.ReadAsync(directory, id.Value, ct)).Orders;
        }
        foreach (var field in Resource.Fields.Concat((Resource.Groups ?? []).Where(group => group.Key != "pedidosOnda").SelectMany(group => group.Fields))
            .Where(field => field.Kind is "reference" or "branch-destination"))
        {
            var available = await directory.OptionsAsync(field, ct);
            options[field] = field.Key is "contaSuperior" or "centroPai" && id is Guid current
                ? available.Where(item => item.Value != current.ToString()).ToArray() : available;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostFreteAsync(string resource,CancellationToken ct)
    {
        if (services.GetService<ExpansionDirectory>() is not { } directory) return NotFound();
        var (input,_)=await ExpansionForms.ReadAsync(Request,services.GetRequiredService<Access>(),ct);
        try { return new JsonResult(await directory.PreviewTransportAsync(resource,input,ct)); }
        catch(InvalidData error) { return BadRequest(new {message=error.Message}); }
    }

    public async Task<IActionResult> OnGetWaveOrdersAsync(string resource, string? search,
        [FromQuery(Name = "page")] int pageNumber, CancellationToken ct)
    {
        if (resource != "ondas" || services.GetService<ExpansionDirectory>() is not { } directory) return NotFound();
        return new JsonResult(await ExpansionPickingWaves.CandidatesAsync(directory, search, pageNumber, ct));
    }

    public async Task<IActionResult> OnPostAsync(string resource, Guid? id, string? q, int? p, CancellationToken ct)
    {
        if (services.GetService<ExpansionDirectory>() is not { } directory) return NotFound();
        var (input, uploads) = await ExpansionForms.ReadAsync(Request, services.GetRequiredService<Access>(), ct);
        var saved = await directory.SaveAsync(resource, id, input, uploads, ct);
        TempData["ExpansionNotice"] = "Registro salvo.";
        return LocalRedirect(Request.PathBase + "/gestao/" + resource + "/" + saved + ExpansionForms.KeepNetwork(ExpansionForms.ListQuery(q,p),resource,Request));
    }

    public ExpansionControl Control(ExpansionField field, string name, string? value, bool inGrid = false)
    {
        var choices = options.GetValueOrDefault(field) ?? field.Options ?? [];
        if (!inGrid && Detail is null) value ??= defaults.GetValueOrDefault(field.Key);
        if (Detail is null && Resource.Key == "sessoes" && field.Key is "estacao" or "conector")
            value = choices.FirstOrDefault(x => x.Value == Request.Query[field.Key].ToString())?.Value;
        return new(field, name, value ?? (field.Key == "tipoConta" ? "Analítica" : null), choices,
            Detail?.Attachments.Any(attachment => attachment.Field == field.Key) == true, inGrid);
    }

    public IReadOnlyList<Dictionary<string,string>> Rows(string key) =>
        (Detail?.Fields.GetValueOrDefault(key) ?? (key=="documentosCarga"?copiedCargo:null)) is { } json ? JsonSerializer.Deserialize<List<Dictionary<string,string>>>(json) ?? [] : [];
}
