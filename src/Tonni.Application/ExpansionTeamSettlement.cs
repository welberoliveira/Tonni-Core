using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    internal async Task PrepareSettlementAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var person=data["colaborador"];
        Need(!Earlier(data["fim"],data["inicio"]),"O fim do acerto não pode anteceder o início.");
        await CheckOpenSettlementAsync(person,data["inicio"],data["fim"],ct);
        var lines=new List<TeamSettlementLine>();
        foreach(var kind in new[]{"comissoes-frota","vales-frota"})
        {
            var records=await LinkedFleetRowsAsync(kind,person,ct);
            foreach(var row in records.OrderBy(r=>r.Id))
            {
                var f=Read(row);
                if(f["colaborador"]!=person || !InTeamPeriod(data,f["data"])) continue;
                Need(row.State!="Pendente","Aprove ou cancele as comissões pendentes antes de fechar o período.");
                if(row.State is not ("Aprovada" or "Liberado") || f.ContainsKey("acerto")) continue;
                lines.Add(new(row.Id,kind,row.Version,row.Name,f["data"],Number(f,"valor")));
            }
        }
        Need(lines.Count>0,"Não há comissões aprovadas nem adiantamentos liberados para este período.");
        var gross=lines.Where(l=>l.Kind=="comissoes-frota").Sum(l=>l.Amount);
        var advances=lines.Where(l=>l.Kind=="vales-frota").Sum(l=>l.Amount);
        data["itensAcerto"]=JsonSerializer.Serialize(lines);
        data["bruto"]=Format(gross);
        data["vales"]=Format(advances);
        data["valor"]=Format(gross-advances);
        data["sentido"]=gross==advances?"Compensação integral":gross>advances?"A pagar":"A devolver pelo colaborador";
    }

    private async Task RequireTeamPaymentAsync(ExpansionRecord row,Dictionary<string,string> f,string? earliest,CancellationToken ct)
    {
        Need(!Earlier(Today(),f["pagamento"]) && (earliest==null || !Earlier(f["pagamento"],earliest)),
            "Confira a data da baixa. Use uma data até hoje e respeite a data do fechamento.");
        foreach(var kind in new[]{"acertos-equipe","pagamentos-parceiros"})
        {
            var paid=await directory.Scope(kind).AsNoTracking().Where(r=>r.State=="Pago" && !r.Archived && r.Id!=row.Id).ToListAsync(ct);
            Need(!paid.Any(r=>SameTeamCode(Read(r)["comprovante"],f["comprovante"])),
                "A referência desta baixa já está em uso na filial.");
        }
    }

    private async Task ActTeamAsync(ExpansionRecord row,Dictionary<string,string> data,string action,Dictionary<string,string> fields,CancellationToken ct)
    {
        Need(!data.ContainsKey("acerto"),"Desfaça o acerto antes de alterar o lançamento.");
        switch(action)
        {
            case "aprovar-comissao":
                var revised=new Dictionary<string,string>(data);
                await PriceCommissionAsync(revised,ct);
                await EnsureUniqueCommissionAsync(row.Id,revised,ct);
                Need(revised.All(pair=>Value(data,pair.Key)==pair.Value),
                    "O cálculo mudou. Edite e salve novamente a comissão antes de aprovar.");
                data["aprovacao"]=Today();
                row.State="Aprovada";
                break;
            case "liberar-vale":
                await CheckAdvanceAsync(data,ct);
                Need(!Earlier(Today(),data["data"]),"O vale ainda não pode ser liberado em data futura.");
                row.State="Liberado";
                break;
            case "pagar-parceiro":
                if(data.ContainsKey("viagem"))
                    Need((await RefAsync("viagens",data,"viagem",ct)).State!="Cancelada","A viagem foi cancelada.");
                await RequireTeamPaymentAsync(row,fields,null,ct);
                data["pagamento"]=fields["pagamento"];
                data["comprovante"]=fields["comprovante"];
                row.State="Pago";
                break;
            case "cancelar-comissao": case "cancelar-parceiro":
                data["motivo"]=fields["motivo"];
                row.State=action=="cancelar-comissao"?"Cancelada":"Cancelado";
                break;
            case "estornar-vale": case "estornar-parceiro":
                data["motivo"]=fields["motivo"];
                data["estornadoEm"]=Today();
                row.State="Estornado";
                break;
            case "fechar-acerto": case "pagar-acerto": case "reabrir-acerto": case "estornar-acerto":
                await ActSettlementAsync(row,data,action,fields,ct);
                break;
            default: throw new MissingRecord();
        }
    }

    private async Task ActSettlementAsync(ExpansionRecord row,Dictionary<string,string> data,string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var close=action=="fechar-acerto";
        var pay=action=="pagar-acerto";
        var reverse=action=="estornar-acerto";
        if(close)
        {
            var revised=new Dictionary<string,string>(data);
            await PrepareSettlementAsync(revised,ct);
            Need(revised["itensAcerto"]==data["itensAcerto"],"A composição mudou. Atualize o rascunho para conferir novamente.");
        }
        if(pay) await RequireTeamPaymentAsync(row,fields,data["fechamento"],ct);
        // Validar e carregar todos os itens antes de alterar a primeira ficha.
        var linked=new List<(ExpansionRecord Row,Dictionary<string,string> Data,bool Commission)>();
        foreach(var line in TeamSettlementLine.Read(data))
        {
            var item=await directory.GetAsync(line.Kind,line.Id,ct);
            var values=Read(item);
            var commission=line.Kind=="comissoes-frota";
            var state=commission?(reverse?"Paga":"Aprovada"):(reverse?"Acertado":"Liberado");
            Need(item.State==state && values["colaborador"]==data["colaborador"] && Number(values,"valor")==line.Amount
                && (close?!values.ContainsKey("acerto") && item.Version==line.Version:Value(values,"acerto")==row.Id.ToString()),
                "Um lançamento mudou ou pertence a outro acerto. Confira o período.");
            linked.Add((item,values,commission));
        }
        Need(linked.Count>0,"O acerto está sem lançamentos.");
        if(close) data["fechamento"]=Today();
        if(pay)
        {
            data["pagamento"]=fields["pagamento"];
            data["comprovante"]=fields["comprovante"];
            data["sentido"]=Number(data,"valor") switch
            {
                >0 => "Pago ao colaborador",
                <0 => "Devolvido pelo colaborador",
                _ => "Compensação integral"
            };
        }
        if(!close && !pay)
        {
            data["motivo"]=fields["motivo"];
            data["sentido"]=reverse?"Baixa estornada":"Fechamento desfeito";
            if(reverse) data["estornadoEm"]=Today();
        }
        row.State=close?"Fechado":pay?"Pago":reverse?"Estornado":"Desfeito";
        foreach(var (item,values,commission) in linked)
        {
            if(close || pay)
            {
                values["acerto"]=row.Id.ToString();
                values["acertoNome"]=row.Name;
                values["situacaoAcerto"]=row.State;
                if(pay)
                {
                    item.State=commission?"Paga":"Acertado";
                    if(commission)
                    {
                        values["pagamento"]=fields["pagamento"];
                        values["comprovante"]=fields["comprovante"];
                    }
                }
            }
            else
            {
                values.Remove("acerto");
                values.Remove("acertoNome");
                values.Remove("situacaoAcerto");
                if(reverse)
                {
                    item.State=commission?"Estornada":"Liberado";
                    if(commission)
                    {
                        values["motivo"]=fields["motivo"];
                        values["estornadoEm"]=Today();
                        values["acertoAnterior"]=row.Id.ToString();
                    }
                }
            }
            directory.Write(item,values,true);
            directory.RecordLinkedEvent(item,"Acerto · "+row.State);
        }
    }
}
