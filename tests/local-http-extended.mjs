import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { verifyLocalForms } from "./local-http-forms.mjs";

const data="2026-12-14", valor="225", status="Ativo";
const email=()=>randomUUID()+"@example.test";

import {officeDocument,officeCrud} from "./local-http-office-invoices.mjs";

async function law({check,mark}) {
    const responsavel="Titular "+mark;
    const cliente=await check("clientes",{telefone:"0000-0000"});
    await officeCrud(check,cliente,officeDocument());
    const processo=await check("processos",{cliente,area:"Cível",classe:"Revisão",fase:"Inicial",tribunal:"TJ",responsavel});
    await check("publicacoes",{processo,data,texto:"Publicação de teste"});
    await check("agenda",{cliente,processo,data,responsavel,hora:"10:00"});
    await check("documentos",{processo},"Documento "+mark);
    await check("honorarios",{processo,cliente,valor,parcelas:"3",data});
    await check("bases-roteiro",{endereco:"Base "+mark,latitude:"-19,92",longitude:"-43.94",veiculos:"2",provedor:"Local",otimizador:"Heurístico",status});
    const projeto=await check("projetos",{cliente,processo,responsavel,data,status:"Em andamento",finalidade:"Contrato"},"Projeto "+mark);
    await check("tarefas",{projeto,responsavel,data,prioridade:"Normal"});
    const base=await check("bases-escritorio",{conteudo:"Rever documentos na unidade",fonte:"Manual",status},"Documento "+mark);
    const contexto=await check("contextos-escritorio",{conteudo:"Somente equipe",versaoTexto:"v1",status},"Contexto "+mark);
    const conjunto=await check("conjuntos-escritorio",{descricao:mark,status,"g.itensConjunto.0.chave":"cidade","g.itensConjunto.0.valor":"Contagem"});
    const tabela=await check("tabelas-escritorio",{descricao:mark,status,"g.regrasTarefa.0.chave":"revisao","g.regrasTarefa.0.prazo":"2","g.regrasTarefa.0.prioridade":"Alta"});
    const habilidade=await check("habilidades-escritorio",{tipo:"Tarefa",modelo:"{{pedido}} em {{dados:cidade}} · {{base}} · {{contexto}}",status});
    const agente=await check("agentes-escritorio",{responsavel,orientacoes:"Revisar documentos",base,contexto,status});
    const fluxo=await check("fluxos-escritorio",{agente,habilidade,conjunto,tabela,regra:"revisao",status});
    await check("rotinas-escritorio",{fluxo,projeto,pedido:mark,proxima:data,intervalo:"14",status});
    await check("apps-escritorio",{fluxo,descricao:mark,categoria:"Atendimento",status});
    await check("equipe",{email:email(),perfil:"Administrador",funcao:"Outra",outraFuncao:"Mediação",uf:"mg",status,comissao:"5"});
    const advogado=await check("advogados",{email:email(),uf:"MG",oab:"1"+randomUUID().slice(0,8),status});
    await check("monitoramentos",{cliente,processo,advogado,inicio:data,termo:"publicação"});
    await check("avisos",{texto:"Reunião de teste",urgente:"true"});
    await check("variaveis-escritorio",{valorTexto:mark,descricao:"Local"});
    await check("config-escritorio",{validadeDias:"10",email:email(),status:"Inativo"});
    await check("menu-escritorio",{perfil:"Todos",ocultarPrazos:"true",status:"Inativo"});
    await check("contas-escritorio",{tipo:"Corrente",inicio:data,inicial:"50",status});
    const configuracao=await check("config-fechamento",{sigla:"QA",contador:mark,email:email(),status,
        "g.regrasMes.0.padrao":"Baixa","g.regrasMes.0.categoria":"Honorários"});
    await check("fechamento-escritorio",{competencia:"2028-10",configuracao,extrato:"0"},"Anexo mensal "+mark);
    await check("conversas",{projeto,texto:"Registro de teste"},"Mensagem "+mark);
    await check("ordens-atendimento",{cliente,data,hora:"11:30",valor,responsavel});
    const fornecedor=await check("fornecedores",{cidade:"Contagem"});
    await check("receber",{cliente,valor,data});
    await check("pagar",{fornecedor,valor,data});
    await check("cobrancas",{cliente,valor,data,meio:"Pix"});
    await check("caixa",{cliente,data,tipo:"Entrada",valor});
    await check("custo-hora",{advogados:"2",horasDia:"5",dias:"20",horasCaso:"8",inad:"5",equipe:"2000",
        aluguel:"1000",sistemas:"150",retirada:"1500",tabela:"120",imposto:"10",margem:"20"});
}

async function charging({check,mark}) {
    const validade="2099-12-31";
    const modeloRede=await check("modelos-recarga",{codigo:mark,status});
    const estacao=await check("estacoes",{endereco:"Rua de testes",cidade:"Contagem",codigo:mark});
    const tarifa=await check("tarifas",{valor:"2.2"});
    await check("conectores",{estacao,tarifa,modeloRede,tipo:"CCS2",potencia:"50",status:"Disponível"});
    const grupoRede=await check("grupos-motoristas",{status});
    const motorista=await check("motoristas",{email:email(),status,grupoRede});
    const cartaoRede=await check("cartoes-recarga",{motorista,status});
    await check("carteira",{motorista,cartaoRede,valor,tipo:"Crédito de teste"});
    await check("faturas",{motorista,competencia:"2026-12",data,valor});
    await check("cupons",{valor:"2",validade,limite:"2"});
    await check("beneficios",{tipo:"Recarga+",obs:"Uso interno",validade});
    await check("saques",{motorista,valor,destinoSaque:"Conta de teste"});
    const dicionario=await check("dicionarios-rede",{tipo:mark,status,"g.termosRede.0.codigo":"REC","g.termosRede.0.rotulo":"Rede",
        "g.termosRede.0.ordem":"1","g.termosRede.0.status":status});
    await check("comunicados",{tipo:"Alerta",idioma:"Português",texto:"Manutenção "+mark,dicionario,assunto:"REC"});
    await check("retornos-rede",{tipo:"Dúvida",contato:email(),texto:"Disponibilidade",estacao});
    await check("versoes-rede",{tipo:"Web",versao:"1.0.1",texto:"Notas do teste"});
    await check("parametros-rede",{codigo:mark,minutos:"15",fator:"0.145",taxa:"0.05",status:"Inativo"});
    await check("menu-rede",{perfil:"Operação",tipo:"Página",destino:"guia-ocpp",ordem:"10",status});
    await check("meios-rede",{tipo:"Pix",ordem:"4",status:"Inativo","g.opcoesRecarga.0.valor":"10","g.opcoesRecarga.0.status":status});
}

export async function verifyExtendedCrud(session) {
    const product=session.base.slice(1);
    assert.ok(["recarga","advocacia"].includes(product));
    const catalog=JSON.parse(await readFile(new URL("../src/Tonni.Modules/ExpansionCatalog.json",import.meta.url),"utf8"));
    const expected=catalog.find(m=>m.slug===product).resources.filter(r=>r.create && r.key!=="sessoes").map(r=>r.key);
    const count=await verifyLocalForms(session,async context=>{
        await (product==="advocacia"?law:charging)(context);
        assert.deepEqual(context.created.map(row=>row.key).sort(),expected.sort());
    });
    console.log(product+" · "+count+" cadastros editáveis com criação, consulta, edição e exclusão.");
}
