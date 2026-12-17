import assert from "node:assert/strict";

const day = "2026-10-09";
const month = "2026-10";
const scenarios = {
  logistica:{
    recebimento:{depositante:"depositante-1",lote:"AUDIT-TONNI",quantidade:7,data:day,depois:true},
    pedidos:{lote:"lote-1",quantidade:2,data:day},
    ocorrencias:{entrega:"ex-entrega",nome:"Atraso",obs:"Ocorrência de teste",data:day,editedName:"Avaria"},
    frota:{placa:"AUD-1234",km:135,status:"Disponível"},
    depositantes:{email:"logistica@example.invalid"},
    docas:{depositante:"depositante-1",data:day+"T10:30",placa:"DEMO-008",tipo:"Recebimento"},
    devolucoes:{lote:"lote-1",quantidade:1,data:day,event:true},
    transferencias:{lote:"lote-2",data:day,event:true},
    inventarios:{lote:"lote-1",quantidade:8,data:day},
    paletes:{lote:"lote-1",local:"A-01-04",status:"Disponível"},
    cotacoes:{origem:"Ponto A",destino:"Ponto B",distancia:20,peso:5,tarifa:2},
    manutencoes:{veiculo:"frota-1",data:day,valor:38},
    faturamento:{depositante:"depositante-1",competencia:month,quantidade:3,custo:42},
    transporte:{entrega:"ex-entrega",tipo:"CT-e",serie:"02",data:day},
  },
  advocacia:{
    clientes:{email:"advocacia@example.invalid"},
    processos:{cliente:"cliente-1",area:"Cível",classe:"Procedimento comum",fase:"Inicial",tribunal:"Tribunal de teste",responsavel:"Ana Dias",
      edit:{cnj:"0007890-00.2026.8.00.0000"}},
    publicacoes:{processo:"processo-1",data:day,texto:"Conteúdo de teste da publicação."},
    agenda:{processo:"processo-1",data:day,responsavel:"Ana Dias"},
    documentos:{processo:"processo-1",attachment:true},
    honorarios:{processo:"processo-1",valor:20,parcelas:1,data:day},
    projetos:{responsavel:"Ana Dias",data:day,status:"Em andamento"},
    tarefas:{projeto:"ex-projeto",responsavel:"Ana Dias",data:day,prioridade:"Normal"},
    equipe:{email:"equipe@example.invalid",perfil:"Advogado"},
    conversas:{projeto:"ex-projeto",texto:"Mensagem de teste."},
  },
  contabilidade:{
    empresas:{cnpj:"TESTE-0418",regime:"Simples Nacional"},
    contas:{codigo:"9.9.99",natureza:"Ativo"},
    lancamentos:{empresa:"empresa-1",data:day,competencia:month,debito:"caixa",credito:"receita",valorDebito:23,valorCredito:23},
    centros:{codigo:"CC-AUD"},
    fiscal:{empresa:"empresa-1",documento:"AUD-FISCAL",tipo:"Entrada",data:day,valor:15},
    financeiro:{empresa:"empresa-1",tipo:"A pagar",data:day,valor:12},
    conciliacao:{empresa:"empresa-1",banco:"Banco de teste",data:day,valor:9},
    folha:{empresa:"empresa-1",cargo:"Auxiliar de teste",admissao:day,valor:800,competencia:month},
    patrimonio:{empresa:"empresa-1",codigo:"ATT-AUD",data:day,valor:25,vidaUtil:12},
    obrigacoes:{empresa:"empresa-1",competencia:month,data:day},
    documentos:{empresa:"empresa-1",tipo:"Demonstrativo",attachment:true},
    sped:{empresa:"empresa-1",tipo:"ECD",competencia:month},
  },
  recarga:{
    estacoes:{endereco:"Avenida Demo, 25",cidade:"Campinas"},
    conectores:{estacao:"estacao-1",tipo:"CCS2",potencia:20,tarifa:"tarifa-1",status:"Disponível"},
    sessoes:{estacao:"estacao-1",conector:"plug-1",pagamento:"Carteira de teste",event:true},
    tarifas:{valor:3.21},
    motoristas:{email:"motorista@example.invalid",status:"Ativo"},
    carteira:{valor:38,tipo:"Crédito de teste",event:true},
    faturas:{competencia:month,valor:78,data:day},
    cupons:{valor:12,validade:day,limite:3},
    beneficios:{tipo:"Recarga+",obs:"Benefício local de teste",validade:day},
  },
  editais:{alertas:{esfera:"Federal"}},
  videoconferencia:{reunioes:{protegida:true,senha:"senha-de-teste"}},
};

export async function auditCrud(product, browser) {
  const {expression,hash,click,clickText,until,save,submit,domainAction} = browser;
  const pages = scenarios[product];
  const registered = await expression("Object.entries(TonniDominios["+JSON.stringify(product)+
    "].pages).filter(([, page])=>page.create).map(([id])=>id).sort()");
  assert.deepEqual(Object.keys(pages).sort(),registered,product+" auditadas todas as rotas de criação");
  const results = {crud:0,event:0};
  for (const [path,scenario] of Object.entries(pages)) {
    const {attachment,event,editedName,edit,...values} = scenario;
    const original = values.nome || "Auditoria "+path;
    const changed = editedName || "Revisão "+path;
    try {
      await hash(path,"!!document.querySelector('.tn-table')");
      await click('.tn-heading [href^="#/'+path+'/novo"]');
      await until("!!document.querySelector('[data-form=novo]')","Abrir tela de criação");
      if (attachment) await expression("(()=>{const dt=new DataTransfer();dt.items.add(new File(['Anexo de auditoria'],'auditoria.txt',{type:'text/plain'}));document.querySelector('#tn-arquivo').files=dt.files;})()");
      await save({...values,nome:original});
      const id = await expression("location.hash.split('/').at(-1).split('?')[0]");
      const detail = "#/"+path+"/detalhe/"+id;
      await until("document.querySelector('h1')?.textContent==="+JSON.stringify(original),"Registro criado");
      await clickText("Voltar à lista");
      await until("location.hash==="+JSON.stringify("#/"+path)+" && !!document.querySelector('.tn-table')","Voltar à lista");
      await click('[href="'+detail+'"]');
      await until("location.hash==="+JSON.stringify(detail)+" && !!document.querySelector('.tn-detail-grid')","Registro consultável na lista");
      if (event) {
        assert.equal(await expression("!!document.querySelector('.tn-heading [href*=\"/editar/\"], [data-action=registro-excluir]')"),false);
        await hash(path+"/editar/"+id,"document.querySelector('h1')?.textContent==='Acesso restrito'");
        if (path==="sessoes") {
          await hash(path+"/detalhe/"+id,"!!document.querySelector('[data-action=dom-encerrar-recarga]')");
          await domainAction("encerrar-recarga");
        }
        results.event++;
        continue;
      }
      const row = '.tn-row-management[data-registro="'+id+'"]';
      const rowLink = '[href^="'+detail+'"]';
      const listPath = path+"?ordem=nome&p=1";
      const listHash = JSON.stringify("#/"+listPath);
      const rowVisible = "!!document.querySelector("+JSON.stringify(row)+")";
      const otherRows = "Array.from(document.querySelectorAll('.tn-row-management[data-registro]'),row=>row.dataset.registro).filter(id=>id!=="+JSON.stringify(id)+").sort()";
      await hash(listPath,rowVisible+" && document.querySelector('[data-form=lista] [name=ordem]')?.value==='nome'");
      const neighbors = await expression(otherRows);
      await click(row+' a[href*="/editar/"]');
      await until("location.hash.includes('/editar/"+id+"?') && !!document.querySelector('[data-form=editar]')","Edição aberta para o registro da linha");
      if (path==="recebimento") {
        await clickText("Cancelar",".tn-heading a");
        await until("location.hash==="+listHash+" && "+rowVisible,"Cancelar a edição e voltar à lista com filtros");
        await click(row+' a[href*="/editar/"]');
        await until("!!document.querySelector('[data-form=editar]')","Reabrir a edição pela linha");
      }
      await submit('[data-form=editar]',{nome:changed,...edit});
      await until("location.hash==="+listHash+" && "+rowVisible+" && document.querySelector('.tn-notice')?.textContent.includes('Registro salvo')","Voltar à lista filtrada após editar");
      await click(rowLink);
      await until("document.querySelector('h1')?.textContent==="+JSON.stringify(changed)+" && !!document.querySelector('.tn-detail-grid')","Conferir alterações no registro da linha");
      if (attachment) {
        await click('[data-action=anexo-open]');
        await until("document.querySelector('dialog[open]')?.textContent.includes('Anexo de auditoria')","Anexo preservado na edição");
        await click('[data-action=dialog-close]');
      }
      await clickText("Voltar à lista");
      await until("location.hash==="+listHash+" && "+rowVisible,"Voltar à lista após consultar o registro");
      await click(row+' [data-action=registro-excluir]');
      await until("document.querySelector('dialog[open] [data-form=excluir]')?.dataset.registro==="+JSON.stringify(id)+
        " && document.querySelector('dialog[open] .tn-dialog-content strong')?.textContent==="+JSON.stringify(changed),"Confirmação identifica o registro da linha");
      await submit('[data-form=excluir]');
      await until("location.hash==="+listHash+" && !("+rowVisible+") && document.querySelector('.tn-notice')?.textContent.includes('Registro excluído')","Retorno à lista filtrada após excluir a linha");
      assert.deepEqual(await expression(otherRows),neighbors,"Outros registros da lista preservados");
      await hash(path+"/detalhe/"+id,"document.querySelector('h1')?.textContent==='Registro indisponível'");
      results.crud++;
    } catch (error) {
      throw new Error(product+"/"+path+" · "+error.message,{cause:error});
    }
  }
  return results;
}

export const crudPages = product => Object.entries(scenarios[product]).filter(([,scenario])=>!scenario.event).map(([path])=>path);
