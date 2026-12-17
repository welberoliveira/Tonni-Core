using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record OpticalAddress(string Cep,string Street,string District,string City,string State);
public sealed record OpticalWelcome(string Name,string Contact,string Priority,string SetupUrl,OpticalLink[] Steps);

public static class OpticalSetup
{
    public const string Key="primeiros-passos";
    private static string Digits(string text)=>new(text.Where(char.IsAsciiDigit).ToArray());
    private static readonly HashSet<string> States=new(
        "AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' '));

    internal static async Task ValidateAsync(ExpansionDirectory directory,Guid id,Dictionary<string,string> data,CancellationToken ct)
    {
        if(await directory.Scope(Key).AnyAsync(r=>!r.Archived && r.Id!=id,ct))
            throw new InvalidData("Você já configurou esta filial. Edite Minha ótica para mudar as preferências.");
        if(data.TryGetValue("cep",out var cep))
        {
            var digits=Digits(cep);
            if(digits.Length!=8 || cep.Any(c=>!char.IsAsciiDigit(c) && c is not ('-' or ' ')))
                throw new InvalidData("Informe o CEP com oito dígitos.");
            data["cep"]=digits[..5]+"-"+digits[5..];
        }
        if(data.TryGetValue("whatsapp",out var contact))
        {
            var digits=Digits(contact);
            if(digits.Length is 12 or 13 && digits.StartsWith("55",StringComparison.Ordinal))digits=digits[2..];
            if(digits.Length is not (10 or 11) || contact.Any(c=>!char.IsAsciiDigit(c) && !" +-()".Contains(c)))
                throw new InvalidData("Informe o WhatsApp com DDD.");
            data["whatsapp"]=digits;
        }
        if(data.TryGetValue("uf",out var uf) && !States.Contains(data["uf"]=uf.ToUpperInvariant()))
            throw new InvalidData("Confira a sigla do estado.");
    }

    internal static async Task<(Guid? Id,Dictionary<string,string> Fields)> CurrentAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        if(directory.Slug!="oticas" || !directory.Access.Unit.Can(Permission.Operations))return (null,[]);
        var row=await directory.Scope(Key).AsNoTracking().SingleOrDefaultAsync(r=>!r.Archived,ct);
        return row is null ? (null,[]) : (row.Id,ExpansionDirectory.Read(row));
    }

    public static async Task<HashSet<string>> HiddenAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        var (_,fields)=await CurrentAsync(directory,ct);
        var hidden=new HashSet<string>();
        if(fields.GetValueOrDefault("ocultarMarketing")=="true")hidden.Add("Marketing");
        if(fields.GetValueOrDefault("ocultarCatalogos")=="true")hidden.Add("Catálogos auxiliares");
        if(fields.GetValueOrDefault("ocultarTesouraria")=="true")hidden.Add("Tesouraria e cobrança");
        return hidden;
    }

    // Somente endereços da filial que o próprio administrador pode consultar.
    public static async Task<OpticalAddress[]> AddressesAsync(ExpansionDirectory directory,CancellationToken ct)
    {
        if(directory.Slug!="oticas" || !directory.Access.Unit.Administrator)return [];
        directory.Resolve("lojas");
        var stores=await directory.Scope("lojas").AsNoTracking().Where(r=>!r.Archived)
            .OrderByDescending(r=>r.Changed).Take(100).ToListAsync(ct);
        return stores.Select(ExpansionDirectory.Read).Where(d=>d.GetValueOrDefault("status")=="Ativo")
            .Select(d=>new OpticalAddress(Digits(d.GetValueOrDefault("cep")??""),d.GetValueOrDefault("logradouro")??"",
                d.GetValueOrDefault("bairro")??"",d.GetValueOrDefault("cidade")??"",d.GetValueOrDefault("uf")??""))
            .Where(a=>a.Cep.Length==8 && a.Street.Length>0).Distinct().GroupBy(a=>a.Cep)
            .Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
    }
}

public static partial class ExpansionOpticalViews
{
    private static void Welcome(Store s,(Guid? Id,Dictionary<string,string> Fields) settings)
    {
        var (id,data)=settings;
        var view=s.View;
        var steps=new List<OpticalLink>();
        bool Yes(string key)=>data.GetValueOrDefault(key)=="true";
        void Add(string key,string text,string suffix="")
        {
            if(s.Can(key) && steps.All(x=>x.Url!=key+suffix))steps.Add(new(key+suffix,text));
        }
        var focus=data.GetValueOrDefault("prioridade")??"";
        if(focus=="Estoque")Add("estoque","Conferir o estoque");
        if(focus=="Dinheiro")Add("fluxo-financeiro","Ver o fluxo financeiro");
        if(focus=="Trazer clientes de volta")Add("pos-venda","Acompanhar retornos");
        if(s.All("clientes").Length==0)Add("clientes","Cadastrar cliente","/novo");
        if(s.All("produtos").Length==0)Add("produtos","Cadastrar produto","/novo");
        if(s.All("vendas").Length==0 && s.Can("vendas"))Add("pdv","Conhecer o balcão");
        if(Yes("oculos"))Add("ordens-servico","Ordens de serviço");
        if(Yes("exames"))Add("exames","Exames");
        if(Yes("crediario"))Add("receber","Crediário");
        if(data.GetValueOrDefault("equipeTipo")=="Eu e minha equipe")Add("atendimento-dia","Horários da equipe");
        Add("produtos-sem-giro","Estoque sem giro");
        if(s.Can("relatorio-vendas") && !Yes("ocultarFinanceiro"))
        {
            var start=s.Today.AddDays(-6);
            var week=s.All("vendas").Where(row=>row.State is "Confirmada" or "Devolução parcial" &&
                row.Registered>=start && row.Registered<=s.Today).ToArray();
            s.Card("semana","Últimos sete dias",Money(week.Sum(x=>x.Num("valor")-x.Num("valorDevolvido"))),
                "Vendas por vendedor","relatorio-vendas?de="+Iso(start)+"&ate="+Iso(s.Today)+"&agrupar=Vendedor");
        }
        if(Yes("ocultarFinanceiro")){view.Periods.Clear();view.Goal=0;}
        static string Section(OpticalCard c)=>c.Key switch
        {
            "minimo" or "proximo" or "vencido"=>"Estoque",
            "hoje" or "ano" or "semana"=>"Dinheiro",
            _ when c.Key.StartsWith("receber",StringComparison.Ordinal) || c.Key.StartsWith("pagar",StringComparison.Ordinal)=>"Dinheiro",
            _=>"Trazer clientes de volta"
        };
        view.Cards.RemoveAll(card=>Section(card) switch
        {
            "Estoque"=>Yes("ocultarEstoque"),
            "Dinheiro"=>Yes("ocultarFinanceiro"),
            _=>Yes("ocultarAtendimento")
        });
        if(focus!="")
        {
            var ordered=view.Cards.OrderByDescending(card=>Section(card)==focus).ToArray();
            view.Cards.Clear();
            view.Cards.AddRange(ordered);
        }
        view.Welcome=new(data.GetValueOrDefault("nome")??"",data.GetValueOrDefault("responsavel")??"",focus,
            OpticalSetup.Key+"/"+(id.HasValue?id.Value+"/editar":"novo"),steps.ToArray());
    }

    // Este cenário nunca carrega registros da empresa e não oferece operações de escrita.
    private static void Example(Store s)
    {
        var selected=s.Choice("tipo","Explorar","Balcão","Estoque","Agenda");
        s.View.Hint="Ambiente de leitura com dados fictícios. As vendas, o estoque e a agenda da filial ficam separados.";
        s.View.Columns=["Área","Exemplo","Detalhe","Situação"];
        void Row(string group,string item,string detail,string status)
        {
            if(selected=="" || group==selected)s.Row(null,group,item,detail,status);
        }
        Row("Balcão","Óculos de grau","Armação e lentes · R$ 480,00","Em laboratório");
        Row("Balcão","Óculos de sol","Pagamento via Pix · R$ 290,00","Entregue");
        Row("Estoque","Armação Oliva","2 unidades · mínimo 5","Reposição");
        Row("Estoque","Estojo Azul","18 unidades · mínimo 6","Disponível");
        Row("Agenda","09h30 · Cliente de exemplo A","Ajuste da armação","Confirmada");
        Row("Agenda","15h00 · Cliente de exemplo B","Retirada dos óculos","Agendada");
        s.Link("painel-loja","Voltar à minha ótica");
    }
}
