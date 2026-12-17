// Confere as evidências de uma rodada contra a versão do Core usada no ensaio.
// Execute com o caminho do diretório de entrega que contém resultado.json.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { parseArgs } from "node:util";
import { gunzipSync } from "node:zlib";
import { readFile, readdir } from "node:fs/promises";
import { basename, join, resolve } from "node:path";
import { expansionProducts, originalProducts } from "../infra/products.mjs";

function checkPendingTotals(pending, expected) {
    const counts = new Map();
    const categories = ["Fluxo ou acesso","Dados externos ou equipamentos","Aplicabilidade","Ajuda e documentação"];
    for (const section of pending.split(/^## /m).slice(1)) {
        const [name,...rows] = section.split(/\r?\n/);
        const values = categories.map(category=>rows.filter(row=>row.startsWith("| "+category+" |"))
            .reduce((sum,row)=>sum+[...row.matchAll(/\]\(</g)].length,0));
        const total = values.reduce((sum,value)=>sum+value,0);
        if (total || ["Logística","Advocacia","Contabilidade","Recarga de veículos","Busca de editais","Videoconferência","Óticas"].includes(name))
            counts.set(name,[...values,total]);
    }
    const total = [...counts.values()].reduce((sum,values)=>sum.map((n,i)=>n+values[i]),[0,0,0,0,0]);
    assert.equal(total.at(-1),expected,"Total de referências classificadas");
    counts.set("**Total**",total);
    const table = pending.split(/^## /m)[0].split(/\r?\n/);
    for (const [name,values] of counts)
        assert.ok(table.includes("| "+name+" | "+values.join(" | ")+" |"),"Contagem de pendências de "+name);
}

// O segundo argumento opcional aponta para os registros brutos da execução local.
const {values,positionals}=parseArgs({allowPositionals:true,options:{historico:{type:"boolean"}}});
assert.ok(positionals.length<=2,"Informe apenas a entrega e a pasta opcional de originais.");
const [report,rawFolder]=positionals;
assert.ok(report,"Informe a pasta da homologação a verificar.");
const folder = resolve(report);
const result = JSON.parse((await readFile(join(folder,"resultado.json"),"utf8")).replace(/^\uFEFF/,""));
const summary = await readFile(join(folder,"homologacao-conjunta.md"),"utf8");
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex").toUpperCase();
async function reference(relative,key,label) {
    const project=new URL(relative,import.meta.url);
    const archive=join(folder,"referencias",basename(relative)+".gz");
    const bytes=values.historico
        ? gunzipSync(await readFile(archive),{maxOutputLength:16*1024*1024})
        : await readFile(project);
    const hint=values.historico ? "Cópia histórica divergente de "+label
        : "A versão atual de "+label+" difere do ensaio. Use --historico para consultar as cópias arquivadas, se disponíveis.";
    assert.equal(sha256(bytes),result.integridade[key],hint);
    return bytes.toString("utf8");
}
const inventory=await reference("../docs/rastreabilidade/expansao-inventario.md","matriz","inventário");
const catalog=JSON.parse(await reference("../src/Tonni.Modules/ExpansionCatalog.json","catalogo","catálogo"));
if(values.historico)console.log("Conferência histórica com os hashes da matriz e do catálogo arquivados na entrega.");
const same = (actual, expected, note) => assert.deepEqual([...actual].sort(),[...expected].sort(),note);
const all = [...originalProducts,...expansionProducts];
const common = ["login","esqueci-a-senha","conta","auditoria","administracao","configuracao/aparencia",
    "perfis","equipe","permissoes","equipe/convites/novo","chamados"];
if (result.oticas) common.push("conta/perfil");
same(catalog.map(m=>m.slug),expansionProducts,"Produtos do catálogo");
same(result.verificacaoHttp.map(m=>m.modulo),expansionProducts,"Produtos testados via HTTP");
if (result.regressaoDotNet.avaliacao || inventory.includes("/oticas/experimentar")) {
    const cases=result.regressaoDotNet.avaliacao;
    assert.equal(cases.length,10);
    for (const name of [
        "ExpansionTrialValidatesBusinessDocumentPhoneEmailAndPlan",
        "ExpansionTrialRejectsWrongProductAlteredAndExpiredLinksAndPublicHttp",
        "ExpansionTrialRequiresExplicitConsentAndMatchingPasswordBeforeProvisioning",
        "ExpansionTrialIsolatesNewHeadquartersAndStopsAtFourteenDays",
        "ExpansionTrialResendAndRepeatedConfirmationCannotCreateAnotherCompany",
        "ExpansionTrialExistingTeamAccountCannotBecomeOwner",
        "ExpansionTrialPricesUseTheWholePortfolioAtTheApplicableRate",
        "ExpansionTrialPlanRequestsAreScopedAndReplayedOnce",
        "ExpansionTrialWithdrawalPreservesHistoryAndDoesNotCloseTheCompany",
        "ExpansionTrialPaymentPreferenceDoesNotCollectCardOrCreateCharges"
    ]) assert.ok(cases.some(test=>test.endsWith(name)),name);
    assert.match(result.integridade.avaliacaoFoco,/^[0-9A-F]{64}$/);
    for (const flow of [
        "Apresentação no Chrome",
        "Exemplos no Chrome",
        "Avaliação no Chrome · oticas",
        "Avaliação no Chrome · contabilidade",
        "Assinatura no Chrome"
    ]) assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
    for (const png of [
        "acesso-tour-logistica",
        "acesso-tour-otica-celular",
        "acesso-sala-celular",
        "acesso-planos-celular",
        "acesso-cadastro-celular",
        "acesso-email-celular",
        "acesso-ativado-celular",
        "acesso-pedido-celular",
        "acesso-previsao"
    ]) assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
}
if (result.regressaoDotNet.diarioFiscal) {
    const js=result.regressaoJavaScript;
    assert.equal(js.total,17);
    assert.equal(js.aprovados,js.total);
    assert.equal(js.falhas,0);
    assert.equal(js.ignorados,0);
    assert.equal(new Set(js.casos).size,js.total);
    for (const name of [
        "uma coincidência numérica no código confirmado é aceita",
        "o mesmo custo fora do código continua protegido",
        "a ficha deve corresponder ao título público completo",
        "um link revogado não tem título autorizado"
    ]) assert.ok(js.casos.includes(name),name);
    assert.ok(Date.parse(result.inicioNavegador) < Date.parse(result.fimNavegador));
}
const totals = {rotinas:0,formularios:0,controles:0,paginasComuns:0};
const fullCrud = result.verificacaoHttp.some(item=>Array.isArray(item.ciclosCrud));
const protectedForms = {logistica:"transferencias",contabilidade:"lancamentos",recarga:"sessoes"};
let crudCount=0, editableCount=0;
const coverage = {referencias:0,comRotaCandidata:0,semRota:0,observacoesDeEscopo:0};
for (const {slug,resources,groups} of catalog) {
    const suite = result.verificacaoHttp.find(r=>r.modulo===slug);
    same(suite.rotasComuns,common,"Rotas comuns de "+slug);
    assert.equal(suite.crud,"Aprovado",slug);
    const pages = resources.map(item=>item.key);
    const menu = groups.flatMap(group=>group.keys);
    for (const key of menu) assert.ok(pages.includes(key),slug+" · item inválido de menu "+key);
    const forms = resources.filter(r=>r.create);
    if (fullCrud) {
        const editable=forms.filter(r=>r.key!==protectedForms[slug]).map(r=>r.key);
        assert.ok(Array.isArray(suite.ciclosCrud),slug+" · lista de cadastros");
        same(new Set(suite.ciclosCrud),editable,slug+" · criação, consulta, edição e exclusão");
        assert.equal(suite.cadastrosDistintos,editable.length,slug);
        crudCount+=suite.ciclosCrud.length;
        editableCount+=editable.length;
    }
    const controls = forms.flatMap(r=>[
        ...r.fields.filter(f=>!f.calculated),
        ...(r.groups??[]).flatMap(g=>g.fields.filter(f=>f.kind!=="file"))
    ]);
    const expected={rotinas:resources.length,formularios:forms.length,controles:controls.length};
    for (const [key,value] of Object.entries(expected)) {
        assert.equal(suite[key],value,slug+" · "+key);
        totals[key]+=value;
    }
    totals.paginasComuns+=common.length;
    const section = inventory.split(/^## /m).find(chunk=>chunk.split(/\r?\n/)[0]===slug);
    assert.ok(section,"Seção da matriz ausente em "+slug);
    const lines = section.split(/\r?\n/).filter(line=>/^\| .*? \| \[.+?\]\(<.+?>\) \| \d+ \| \d+ \| /.test(line));
    const routes = lines.filter(line=>line.split(" | ").at(-1).startsWith("\x60/"));
    for (const row of routes) {
        const url = row.split(" | ").at(-1).split("\x60")[1];
        assert.ok(url.startsWith("/"+slug+"/"),"Rota de outro produto em "+slug);
        if (url.startsWith("/"+slug+"/gestao/"))
            assert.ok(pages.includes(url.split(/[/?]/)[3]),"Rota ausente do catálogo: "+url);
    }
    const annotations = lines.filter(line=>line.split(" | ").at(-1).includes(" · ")).length;
    const stats = {referencias:lines.length,comRotaCandidata:routes.length,semRota:lines.length-routes.length,observacoesDeEscopo:annotations};
    assert.ok(section.includes(lines.length+" referências · "+routes.length+" com rota candidata · "+
        stats.semRota+" sem rota · "+annotations+" com observações de escopo"),"Resumo da matriz em "+slug);
    for (const [key,value] of Object.entries(stats)) coverage[key]+=value;
    if (slug==="editais" && section.includes("/editais/consulta/ata-sessao")) {
        const evidence=result.consultasPublicas;
        assert.equal(stats.semRota,0);
        const sourceRoutes=[
            ["compras-gov-br", "07", "ata-sessao"],
            ["portal-de-compras-publicas", "04", "oportunidades?grupo=me"],
            ["portal-de-compras-publicas", "05", "oportunidades?grupo=baixa"]
        ];
        for(const [source,id,route] of sourceRoutes){
            const line=lines.find(item=>item.includes(source+"/analise.md#s-"+id+"-"));
            assert.ok(line?.includes("`/editais/consulta/"+route+"` · "),source+" · "+id);
        }
        assert.equal(evidence.testesFocados,8);
        same(result.regressaoDotNet.consultasPublicas.map(name=>name.split(".").at(-1)),[
            "ExpansionProcurementConfirmsTheReturnedIdentifierAndUsesOnlyOfficialAddress",
            "ExpansionProcurementRequiresAllFiveHexadecimalPartsBeforeSubmitting",
            "ExpansionProcurementDistinguishesMissingSessionFromUnavailabilityAndMismatch",
            "ExpansionProcurementCombinesFiltersAndBindsTheCityToTheSelectedState",
            "ExpansionProcurementKeepsThePortalClassificationAcrossPagesAndOverlappingBenefits",
            "ExpansionProcurementRejectsWrongClassificationIncompletePagesAndUntrustedLinks",
            "ExpansionProcurementEmptyResultsMustBeConfirmedAndInvalidQueriesDoNotReachSource",
            "ExpansionProcurementStopsOnMismatchedMunicipalCatalogAndAllowsRetry"
        ],"Consultas das fontes de Editais");
        for(const key of ["consultasFoco","consultasChrome","consultasHttp","consultasAntes","consultasDepois","menuInicial","grupoAntes"])
            assert.match(result.integridade[key],/^[0-9A-F]{64}$/);
        for(const name of ["ata-ausente-celular","ata-sessao","oportunidades-me","oportunidades-pagina","oportunidades-baixa-celular","oportunidades-vazio"])
            assert.ok(result.imagens.some(image=>image.arquivo===name+".png"),name);
        for(const flow of ["Ata no Chrome ·","Exclusividade no Chrome ·","Concorrência no Chrome ·"])
            assert.ok(result.navegador.some(line=>line.startsWith(flow)),flow);
    }
    if (["contabilidade","advocacia"].includes(slug) && pages.includes("central-emissao")) {
        assert.ok(["notas-escritorio","emitentes-notas"].every(key=>forms.some(form=>form.key===key)));
        const tests=result.regressaoDotNet.notasEscritorio;
        same(tests.map(name=>name.split(".").at(-1)),[
            "ExpansionOfficeInvoiceReplaysExternalReturnAndProtectsCancelledNumber",
            "ExpansionOfficeInvoiceChecksProfileAfterEditAndKeepsCustomerSnapshot",
            "ExpansionOfficeInvoiceRejectsWrongCompanyAndMixedDestinations",
            "ExpansionOfficeInvoiceRequiresExactTotalsFreightAndDate",
            "ExpansionOfficeInvoiceRejectsDuplicateProfileAndBadSettings",
            "ExpansionOfficeInvoiceRequiresAdministrationAndProtectsProfile",
            "ExpansionOfficeInvoiceReadsCertificateWithoutKeepingPasswordOrFile",
            "ExpansionOfficeInvoiceValidatesDpsSignatureServiceAndRepeatedOperation",
            "ExpansionOfficeInvoiceMatchesSignedGoodsAndRefusesOtherInvoiceNumber"
        ],"Emissão e retorno por escritório");
        for(const name of ["notasFoco","notasAntes","notasChrome"])
            assert.match(result.integridade[name],/^[A-F0-9]{64}$/);
        const output=result.navegador;
        assert.ok(output.some(line=>line.startsWith("Notas no Chrome · "+slug+" ·") && line.includes("retorno externo")));
        assert.ok(output.some(line=>line.startsWith("Produtos no Chrome ·") && line.includes("82,50")));
        for(const name of ["notas-rapida-celular","notas-painel-contabil","notas-produtos","notas-configuracao","notas-retorno-celular","notas-painel-juridico"])
            assert.ok(result.imagens.some(img=>img.arquivo===name+".png"),name);
    }
    if (slug==="contabilidade" && pages.includes("notas-diario")) {
        assert.ok(pages.includes("saude-fiscal") && pages.includes("prontidao-fiscal"));
        const cases=result.regressaoDotNet.diarioFiscal;
        assert.equal(cases.length,7);
        for (const name of [
            "ExpansionFiscalJournalPostsOnceReconcilesReversalAndReopensOnlyItsOwnNote",
            "ExpansionFiscalJournalRejectsCrossFirmDuplicatesMixedMonthsAndBadAccounts",
            "ExpansionFiscalJournalRevalidatesEntireBatchAndClosedPeriodBeforeWriting",
            "ExpansionFiscalJournalChecksBranchSealedPreviewAndAccountChanges",
            "ExpansionFiscalJournalScopesSignedXmlAndRejectsDuplicatesAndTestFiles",
            "ExpansionFiscalJournalSharesOnlyAuthorizedOriginalsForMonthUntilRevocation",
            "ExpansionFiscalJournalCalculatesReadinessAndMonthlyPrioritiesByCompany"
        ]) assert.ok(cases.some(test=>test.endsWith(name)),name);
        assert.match(result.integridade.diarioFoco,/^[0-9A-F]{64}$/);
        for (const flow of ["Diário fiscal no Chrome","XML do contador no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["diario-prontidao","diario-carteira","diario-lote","diario-previa-celular","diario-resultado-celular","diario-portal-celular"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
    }
    if (slug==="oticas" && pages.includes("regua-pix")) {
        assert.ok(pages.includes("menu-loja") && pages.includes("email-proprio"));
        const cases=result.regressaoDotNet.dominio;
        assert.equal(cases.length,8);
        for (const name of [
            "ExpansionSenderRejectsWrongRecordAndUnavailableResolverAndInvalidatesOldProof",
            "ExpansionSenderRequiresCompanyManagerAndIsolatesBranches",
            "ExpansionSenderReplaysOnceAndChecksPermissionAndDomainBeforeDispatch",
            "ExpansionSenderRejectsChangedCustomerAndKeepsLawNotesPrivate",
            "ExpansionSenderOpticalQuoteUsesSalePricesAndRejectsExpiredAndCanceledDocuments",
            "ExpansionStorePixUsesOpenBalanceAndInvalidatesChangedTitles",
            "ExpansionStorePixProtectsConfigurationAndWithdrawsCodesWhenDisabled",
            "ExpansionStoreMenuRestrictsTheBranchAndIndividualWithoutGrantingExtraRights"
        ]) assert.ok(cases.some(test=>test.endsWith(name)),name);
        assert.match(result.integridade.dominioFoco,/^[0-9A-F]{64}$/);
        same(result.configuracoes, [
            "/advocacia/gestao/email-proprio","/oticas/gestao/email-proprio",
            "/oticas/gestao/regua-pix","/oticas/gestao/menu-loja"
        ].map(path=>path+" · campos e comandos de configuração conferidos"), "Formulários de configuração");
        const pix=result.oticas.pix;
        assert.equal(pix.leitura,"Aprovada");
        assert.equal(pix.largura,480);
        assert.equal(pix.altura,480);
        assert.equal(pix.sha256Log,result.oticas.etiqueta.sha256Log);
        for(const value of [pix.sha256Pixels,pix.sha256Codigo]) assert.match(value,/^[A-F0-9]{64}$/i);
        for (const flow of ["Recuperação no Chrome","Domínio no Chrome · advocacia","Domínio no Chrome · oticas","Proposta no Chrome · advocacia","Proposta no Chrome · oticas","Pix no Chrome","Menu da loja no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["oticas-recuperar-acesso","remetente-dns","remetente-honorarios","remetente-oticas-celular","remetente-historico-celular","pix-fila","pix-codigo-celular","menu-operador-celular"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
    }
    if (slug==="recarga" && pages.includes("parametros-rede")) {
        const tests=result.regressaoDotNet.recarga;
        assert.equal(tests.length,15);
        for (const test of [
            "ProtectsDraftAndValidatesDictionaryOnPublication",
            "FeedbackScopesContactAndKeepsReplyAcrossReopening",
            "KeepsOneVersionAndMenuPerProfile",
            "ValidatesPrepaymentAndUniqueExternalReceipt"
        ]) assert.ok(tests.some(name=>name.endsWith("ExpansionChargingOffice"+test)),test);
        assert.equal(tests.filter(name=>name.includes("ExpansionChargingOfficeClosesManualOnceWithFrozenTerms")).length,4);
        for (const flow of ["Equipamentos no Chrome","Rede no Chrome","Menu de recarga no Chrome","Monitoramento no Chrome","Carga manual no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["rede-comunicados","rede-atendimento-celular","rede-guia-ocpp","rede-guia-celular","rede-parametros","rede-pagamento-celular","rede-interrupcao-celular","rede-monitoramento","rede-carga-manual","rede-carteira"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        assert.ok(result.integridade.centralFoco,"Resultados de Recarga");
    }
    if (slug==="advocacia" && pages.includes("agentes-escritorio")) {
        const cases=result.regressaoDotNet.automacao;
        assert.equal(cases.length,15);
        for (const test of [
            "ExpansionAutomationTaskClosesWithoutSendingAnAccountingMessage",
            "ExpansionAutomationDockCheckIsFinalAndKeepsItsHistory",
            "ExpansionAutomationApprovesOneReviewedTaskAndPreservesPriorProposal",
            "ExpansionAutomationRejectsUnknownTokensDuplicateKeysAndMissingTaskRule",
            "ExpansionAutomationClosedReviewNeverCreatesATaskOrReopens",
            "ExpansionAutomationRechecksKnowledgeBeforeApproval",
            "ExpansionAutomationSchedulesOnceAndSkipsMissedPeriods",
            "ExpansionAutomationStaffCannotApproveOrReadOtherRequests",
            "ExpansionAutomationBranchScopeHidesRequestsAndTheirAttachments",
            "ExpansionAutomationStaleReviewProtectsChangesAndOtherDrafts",
            "ExpansionAutomationRoutesVisitOpenOrdersOnceAndPreserveSchedules",
            "ExpansionAutomationRoutesValidateCoordinatesOriginAndFilters",
            "ExpansionAutomationRoutesSendCoordinatesOnlyAfterApproval",
            "ExpansionAutomationRoutesRejectStaleOrChangedSelection",
            "ExpansionAutomationRoutesRejectIncompleteProviderSequence"
        ]) assert.ok(cases.some(name=>name.endsWith(test)),test);
        for (const flow of ["Automação no Chrome","Rotina no Chrome","Rotas jurídicas no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["juridico-modelo","juridico-revisao","juridico-revisao-celular","juridico-tarefa-celular","juridico-minuta","juridico-execucoes","juridico-rotas","juridico-rota-celular"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        for (const key of ["automacaoFoco","antesFechamentos","depoisFechamentos","ondasERotas"])
            assert.match(result.integridade[key],/^[0-9A-F]{64}$/);
    }
    if (slug==="advocacia" && section.includes("/advocacia/escritorio/duvidas")) {
        assert.equal(stats.semRota,0);
        for(const [entry,route] of [["S-12","pesquisas/terceiros"],["S-23","pesquisas/veiculos"],["S-13","escritorio/duvidas"]])
            assert.ok(lines.some(line=>line.includes("Painel Adv") && line.includes("["+entry+" ") &&
                line.includes("/advocacia/"+route+"` · ")),entry+" · verificar escopo de "+route);
        const features=result.pesquisasJuridicas;
        assert.equal(features.fonteExterna,"Simulada em loopback");
        assert.equal(features.assistente,"Inferência local");
        assert.equal(features.testesPesquisa,8);
        assert.equal(features.testesAssistente,6);
        assert.equal(features.visor,390);
        same([...result.regressaoDotNet.pesquisaJuridica,...result.regressaoDotNet.assistenteJuridico]
            .map(test=>test.split(".").at(-1)),[
            "ExpansionResearchSeparatesNamesDocumentsAndMatchesWithoutDuplicatingCases",
            "ExpansionResearchOabRequiresExactStateAndApprovedMonitoring",
            "ExpansionResearchVehicleHistoryProtectsReplaysAndArchive",
            "ExpansionResearchRejectsInconsistentVehicleReturnsBeforePersistence",
            "ExpansionResearchRejectsOtherBranchAndNonAdministrativeVehicleAccess",
            "ExpansionResearchValidatesConsentAndForwardsMinimalCriteria",
            "ExpansionResearchRefusesBadProtocolAndNeverTreatsOutageAsEmpty",
            "ExpansionResearchBridgeIsDisabledWithoutScopedCredentialsAndSafeEndpoint",
            "ExpansionAssistantChecksConsentContextAndScope",
            "ExpansionAssistantWithdrawsStalePreviewAndOmitsPrivateNarratives",
            "ExpansionAssistantDeclinesOtherOfficeAndStaff",
            "ExpansionAssistantSeparatesTranscriptionChecksAndReadOnlyQuestions",
            "ExpansionAssistantChecksFilesAndScannerBeforeReading",
            "ExpansionAssistantNoFakeAnswerWithoutLocalModels"
        ],"Testes de pesquisa e atendimento jurídico");
        for(const flow of ["Terceiros","Veículos","Leitura","Dúvidas"])
            assert.ok(result.navegador.some(line=>line.startsWith(flow+" no Chrome ·")),flow);
        for(const capture of ["pesquisa-partes","pesquisa-oab-celular","pesquisa-fonte-celular","veiculos-inconsistente-celular","veiculos-retorno","veiculos-historico-celular","duvidas-contexto","duvidas-imagem-celular","duvidas-audio-celular","duvidas-resposta-celular","duvidas-conversa","duvidas-processo"])
            assert.ok(result.imagens.some(item=>item.arquivo===capture+".png"),capture);
        for(const name of ["pesquisaJuridicaFoco","assistenteFoco","pesquisaAntes","pesquisaDepois","assistenteInicial",
            "modelosLocais","leituraAlerta","leituraCaminho","leituraLocal","modeloAmbiente"])
            assert.match(result.integridade[name],/^[0-9A-F]{64}$/);
    }
    if (slug==="advocacia" && pages.includes("monitoramentos")) {
        const tests=result.regressaoDotNet.advocacia;
        assert.equal(tests.length,15);
        for (const test of [
            "MovesPortfolioWithoutExposingNarrative",
            "WatchScopesClientDateTermAndAttorney",
            "BulletinRequiresApprovalAndSeparatesRoles",
            "ProjectsKeepConversationLinksAndWeekBoundaries",
            "PreferencesPreserveOverridesAndVariables",
            "ClosingRejectsMismatchAndStaleRowsThenLocksMonth",
            "ClosingIncludesReceiptsAndReversalsInOrder"
        ]) assert.ok(tests.some(name=>name.endsWith("ExpansionLawPractice"+test)),test);
        for (const flow of ["Carteira no Chrome","Escritório no Chrome","Fechamento no Chrome","Menu jurídico no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["juridico-carteira","juridico-semana","juridico-aprovacoes","juridico-entrada-celular","juridico-acompanhamento","juridico-fechamento","juridico-contas-celular"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        assert.ok(result.integridade.escritorioFoco,"Resultados de Advocacia");
    }
    if (slug==="logistica" && result.frota) {
        for (const [key,value] of Object.entries({...stats,...expected})) assert.equal(result.frota[key],value,key);
        const keys=groups.filter(group=>["Transporte e frota","Uso e manutenção","Controle da frota","Rastreamento de entregas"].includes(group.label)).flatMap(group=>group.keys);
        if(pages.includes("painel-cte")) {
            const docs=result.documentosTransporte;
            const identifiers=groups.find(group=>group.label==="Documentos do transporte").keys;
            const records=["perfil-cte","perfil-mdfe","conhecimentos","manifestos","faixas-cte"];
            same(identifiers,[...records,"painel-cte","painel-mdfe"],"Documentos do transporte");
            same(forms.filter(row=>identifiers.includes(row.key)).map(row=>row.key),records,"Cadastros de CT-e e MDF-e");
            assert.equal(docs.cadastrosEditaveisTestados,records.length);
            assert.ok(records.every(id=>suite.ciclosCrud.includes(id)));
            assert.equal(docs.transmissaoTestada,false);
            assert.equal(docs.emissaoExterna,true);
            const tests=result.regressaoDotNet.documentosTransporte;
            assert.equal(docs.testesFocados,tests.length);
            same(tests.map(name=>name.split(".").at(-1)),[
                "ExpansionFreightDocumentCteTotalsReplayAndCancel",
                "ExpansionFreightDocumentBlocksInvalidatedRangeAndDuplicateProtocol",
                "ExpansionFreightDocumentRechecksRangeAndReason",
                "ExpansionFreightDocumentManifestProtectsCteUntilClosure",
                "ExpansionFreightDocumentManifestValidatesOwnCargoAndVehicle",
                "ExpansionFreightDocumentRejectsMixedCargoAndEnvironment",
                "ExpansionFreightDocumentValidatesKeysAndEventDates",
                "ExpansionFreightDocumentGuardsTaxAndRequiredCargo",
                "ExpansionFreightDocumentProtectsProfileAndReviewSnapshots",
                "ExpansionFreightDocumentProfileIdentityAndPermissions",
                "ExpansionFreightDocumentBoardFiltersByIssuerMonthStateAndCargo",
                "ExpansionFreightDocumentMatchesShipmentAndFindsLinkedKeyWithoutChangingStock"
            ],"Documentos de transporte");
            for(const key of ["documentosFoco","documentosChrome","motoristaChromeAntes"])assert.match(result.integridade[key],/^[0-9A-F]{64}$/);
            for(const flow of ["CT-e no Chrome ·","MDF-e no Chrome ·","Faixas no Chrome ·"])
                assert.ok(result.navegador.some(line=>line.startsWith(flow)),flow);
            for(const png of ["mdfe-parametros","cte-autorizacao-informada","cte-painel","cte-cartoes-celular","mdfe-encerrado-celular","mdfe-painel","cte-inutilizacao"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
            for(const [id,route] of Object.entries({
                "04":"painel-cte","05":"conhecimentos","06":"conhecimentos","07":"faixas-cte","08":"perfil-cte",
                "13":"painel-mdfe","14":"manifestos","15":"manifestos","16":"perfil-mdfe",
                "99":"conhecimentos","100":"manifestos","103":"conhecimentos"})){
                const row=section.split(/\r?\n/).find(line=>line.includes("dotcompany-transportadora/analise.md#s-"+id+"-"));
                assert.ok(row?.includes("`/logistica/gestao/"+route+"` · "), "Vínculo e limite funcional da ficha S-"+id);
            }
        }
        if(pages.includes("rotas-ao-vivo")) {
            const tests=result.regressaoDotNet.motorista;
            assert.equal(tests.length,9);
            for(const suffix of [
                "ExpansionDriverScheduleIsIndividualAndRevocable",
                "ExpansionDriverGpsIdentifiesVehicleAndDoesNotReplacePositionsWithPings",
                "ExpansionDriverGpsRejectsInvalidAndOutOfOrderData",
                "ExpansionDriverFailureKeepsReservationUntilConfirmedAndManualClosureReleasesCar",
                "ExpansionDriverArrivalAndReviewOnceWithAutomaticClosure",
                "ExpansionDriverQueueHonorsConsentKillSwitchAndRevocation",
                "ExpansionDriverWeeklySummaryRunsOnceAfterSevenOnMonday",
                "ExpansionDriverPreventsDoubleAssignmentAndUnboundCoordinates",
                "ExpansionDriverSettingsValidateTemplatesAndScope"
            ])assert.ok(tests.some(name=>name.endsWith(suffix)),suffix);
            for(const check of ["Motorista no Chrome","GPS no Chrome","Avisos no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(check)),check);
            for(const name of ["motorista-gps","motorista-entregas-celular","motorista-rotas-ao-vivo","motorista-mapa-celular","motorista-avaliacao-celular"])
                assert.ok(result.imagens.some(img=>img.arquivo===name+".png"),name);
            assert.match(result.integridade.motoristaFoco,/^[0-9A-F]{64}$/);
            assert.match(result.integridade.vinculoInicial,/^[0-9A-F]{64}$/);
            assert.match(result.integridade.romaneioInicial,/^[0-9A-F]{64}$/);
            for(const page of ["Motorista","Avisos"])
                assert.ok(result.navegador.some(line=>line.startsWith(page+" no Chrome") && line.includes("atualização automática")),page);
        }
        const fleetForms=forms.filter(r=>keys.includes(r.key) && r.key!=="ocorrencias");
        assert.equal(result.frota.cadastrosEditaveisTestados,fleetForms.length);
        assert.equal(result.regressaoDotNet.frota.length,result.frota.testesFocados);
        assert.ok(result.regressaoDotNet.frota.every(name=>name.includes("ExpansionFleet")));
        assert.ok(result.navegador.some(line=>line.includes("Frota · conflito de reserva recusado")));
        assert.ok(result.navegador.some(line=>line.includes("Frota · 3 abastecimentos")));
        if (pages.includes("acertos-equipe")) {
            const tests=result.regressaoDotNet.equipe;
            assert.equal(tests.length,9);
            assert.match(result.integridade.equipeFoco,/^[a-f0-9]{64}$/i);
            for(const repetitions of [result.integridade.repeticoesSalas,result.integridade.repeticoesArmazem]) {
                assert.equal(repetitions.length,2);
                for(const hash of repetitions) assert.match(hash,/^[a-f0-9]{64}$/i);
            }
            for(const test of ["FiltersStaffAndComparesQualityIntervals","CommissionRepricesStaleRuleAndPreventsDuplicateOrigins",
                "InvoiceAndReceiptCannotDoublePayOrLoseTheirSource","ClosingRejectsStaleAndOverlappingSettlements",
                "PartnerPaymentsRejectReusedReferencesAndReconcileReversal","FiltersRespectScopeAndProtectFinance"])
                assert.ok(tests.some(name=>name.endsWith("ExpansionTeam"+test)),test);
            assert.equal(tests.filter(name=>name.includes("ExpansionTeamLedgerChargesOnlyNetSettlementAndProtectsReplay")).length,3);
            for(const flow of ["Comissão no Chrome","Acerto no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for(const png of ["equipe-qualidade","equipe-comissao","equipe-painel","equipe-fechamento","equipe-baixa-celular","equipe-extrato-celular","equipe-parceiro"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        if (pages.includes("faturas-transporte")) {
            const tests=result.regressaoDotNet.transporte;
            const orders=pages.includes("ordens-oficina");
            assert.equal(tests.length,orders?13:7);
            if(orders){
                for (const test of ["PricesAreServerSideAndApprovalLocksCatalogSnapshot",
                    "BlocksVehicleAndBoxUntilCompletionOrCancellation",
                    "BillingIgnoresCashAndFreeOrdersAndRestoresAfterReversal",
                    "KeepsTripRouteAndWaitsForReturn",
                    "FiltersSearchAndPermissions",
                    "RejectsInvalidItemsAndRequiresCustomerForBilling"])
                    assert.ok(tests.some(name=>name.endsWith("ExpansionTransportOrder"+test)),test);
                for(const flow of ["Catálogo no Chrome","Ordem no Chrome"])
                    assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
                for(const png of ["ordem-catalogo","ordem-composicao","ordem-oficina","ordem-fatura","ordem-transporte","ordem-painel-celular"])
                    assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
            }
            assert.match(result.integridade.transporteFoco,/^[a-f0-9]{64}$/i);
            for(const test of ["RouteKeepsStopsAndValidatesOvernightCollisions","FreightRateChecksDestinationClientPeriodAndMinimum",
                "StorageRuleLocksModeRejectsOverlapAndUsesAllowance","BillRejectsChangedPreviewAndDuplicateBinding",
                "ReceiptUsesOnlyOutstandingBalanceAndReversesLastPayment","ShowsPhysicalInventoryAndCompletedDelivery",
                "DashboardLimitsFinancialDataAndKeepsTripMetrics"])
                assert.ok(tests.some(name=>name.endsWith("ExpansionTransport"+test)),test);
            for(const flow of ["Rota no Chrome","Fretes no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for(const png of ["transporte-rota","transporte-cotacao","transporte-conciliacao","transporte-painel","transporte-painel-celular","transporte-fatura-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        if (pages.includes("importacoes-nfe")) {
            const cases=result.regressaoDotNet.recebimentoNfe;
            assert.equal(cases.length,7);
            for(const name of ["ExpansionInvoiceAuthenticatesXmlKeepsBytesAndDoesNotDuplicateKey",
                "ExpansionInvoiceRequiresBranchAndSupervisorForDataAndDownload",
                "ExpansionInvoiceRevalidatesEveryItemAndPostsOnlyAfterCountingOnce",
                "ExpansionInvoiceRejectedCountingReopensSameOriginalAndAllowsDiscardBeforePosting",
                "ExpansionInvoiceSeparatesTestNotesAndManualReceiptsInEitherOrder",
                "ExpansionInvoiceLabelSearchIsExactAndReturnsOnlyLocalActiveRecords",
                "ExpansionInvoiceDocumentTrackingMatchesReferenceAndRespectsExportFilter"])
                assert.ok(cases.some(test=>test.endsWith(name)),name);
            assert.match(result.integridade.recebimentoNfeFoco,/^[0-9A-F]{64}$/);
            for (const flow of ["NF-e no Chrome","Recebimento de NF-e no Chrome","Etiqueta no Chrome","Rastreio no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for (const png of ["nfe-importar","nfe-vinculos","nfe-contagem-celular","nfe-recebida","etiqueta-palete-celular","rastreio-documento","rastreio-cartoes-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        if (pages.includes("portal-depositante")) {
            const cases=result.regressaoDotNet.depositante;
            assert.equal(cases.length,4);
            for (const name of ["ExpansionDepositorScopesEverySectionAndRejectsRevokedLinks",
                "ExpansionDepositorSpreadsheetIsAtomicAndNeedsApproval",
                "ExpansionDepositorAuditKeepsDiffAndMasksPrivateContact",
                "ExpansionDepositorFleetUnitsAndReminderPolicyApplyPerBranch"])
                assert.ok(cases.some(test=>test.endsWith(name)),name);
            assert.match(result.integridade.depositanteFoco,/^[0-9A-F]{64}$/);
            for (const flow of ["Solicitações no Chrome","Portal do depositante no Chrome","Administração logística no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for (const png of ["depositante-estoque","depositante-pedido-celular","depositante-aprovacao","logistica-auditoria","logistica-arquivos-celular","guia-armazem"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        if (pages.includes("ondas")) {
            const waves=[...result.regressaoDotNet.logistica,...result.regressaoDotNet.armazem].filter(test=>test.includes("Wave"));
            for (const test of ["AllocatesAndReconcilesPickingWavesBeforeDispatch","BlindWaveChecksQuantityBeforeReleaseAndCancelsWithoutLeaking",
                "LifeLimitProtectsOrderAndEntireWave",'WavesReserve(policy: "FIFO"','WavesReserve(policy: "FEFO"'])
                assert.ok(waves.some(name=>name.includes(test)),test);
            for (const flow of ["Formulário da onda sem lacunas ou duplicações após substituir pedidos",
                "Onda · segunda página atrasada descartada ao mudar o filtro","Onda · resposta antiga descartada após nova busca","Onda · paginação retomada após interrupção","Onda · busca interrompida e retomada com Enter","Onda · seleção em buscas diferentes","Onda · reenvio da liberação sem duplicar a reserva",
                "Seleção em lote, busca, edição, reserva e consolidação","Dois rascunhos com pedidos em comum",
                "Divergência, bloqueio da conclusão precoce","Cancelamento em tela estreita devolveu o pedido à fila",
                "Onda · cancelamento antigo reenviado","Onda · troca de um pedido no limite de 50","Filtro sem vaga, foco e reposição de pedido oculto",
                "limite de 50 entre 51 pedidos e recusa sem reserva parcial","Onda · recusa sem reservas quando um pedido foi reagendado",
                "Onda com conferência cega em duas contas"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for (const png of ["onda-paginacao-interrompida","onda-busca-interrompida","onda-selecao","onda-concluida","onda-divergencia","onda-conferencia-cega","onda-cancelada-celular",
                "onda-reserva-celular","onda-limite","onda-limite-filtro","onda-validade"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        if (pages.includes("importar-planilha")) {
            const tests=result.regressaoDotNet.armazem;
            assert.equal(tests.length,6);
            assert.equal(result.armazem.testesFocados,tests.length);
            const targets=["produtos","depositantes","fornecedores","transportadoras","armazens","enderecos"];
            same(result.armazem.reenvioConferido,targets,"Reenvio dos cadastros");
            assert.equal(result.armazem.modelosPorFormato,targets.length+1);
            same(result.armazem.formatosModelo,["CSV","XLSX"],"Modelos de importação");
            const documentForms=groups.find(group=>group.label==="Documentos do transporte")?.keys??[];
            const warehouseForms=forms.filter(r=>!fleetForms.includes(r) && !documentForms.includes(r.key)
                && !["depositantes",protectedForms.logistica].includes(r.key));
            assert.equal(result.armazem.cadastrosEditaveisTestados,warehouseForms.length);
            assert.equal(tests.filter(name=>name.includes("ExpansionWarehouseOrderImportPicksOnlyTheSelectedOwnersLotsAndWavesReserve")).length,2);
            for(const flow of ["CatalogKeepsStockAndPlacesConsistent","PreviewRejectsPartialImportsAndStaleInventory",
                "LifeLimitProtectsOrderAndEntireWave","ExcelAndTextImportValidateFieldsAndScope"])
                assert.ok(tests.some(name=>name.endsWith("ExpansionWarehouse"+flow)),flow);
            assert.match(result.integridade.armazemFoco,/^[0-9A-F]{64}$/);
            assert.ok(result.navegador.some(line=>line.includes("Armazém no Chrome") && line.includes("FEFO em dois lotes")));
            for(const png of ["armazem-recusada","armazem-previa","armazem-ocupacao","armazem-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
    }
    if (slug==="videoconferencia" && section.includes("/videoconferencia/sala/{id}#groups")) {
        assert.match(result.integridade.salasFoco,/^[0-9A-F]{64}$/);
        const pending = await readFile(join(folder,"pendencias-sem-rota.md"),"utf8");
        assert.equal(sha256(pending),result.integridade.pendencias);
        const references = inventory.split(/\r?\n/).filter(row=>/\| (Pendente · |Equivalência a revisar \|)/.test(row))
            .map(row=>row.match(/\]\(<\.\.\/\.\.\/(.+?)>\)/)[1]);
        assert.equal(references.length,result.matriz.semRota);
        assert.equal(new Set(references).size,references.length,"Referências sem rota repetidas");
        checkPendingTotals(pending,references.length);
        same([...pending.matchAll(/\]\(<\.\.\/\.\.\/\.\.\/(.+?)>\)/g)].map(m=>m[1]),references,"Pendências sem rota candidata");
        assert.ok(summary.includes("(pendencias-sem-rota.md)"));
        const tests=result.regressaoDotNet.videoconferencia;
        if(result.tentativaAnterior)
            assert.ok(result.navegador.some(line=>line.includes("Sala no Chrome · ferramentas e chat carregados")),
                "As consultas iniciais precisam terminar antes da conexão da mídia.");
        assert.ok(tests.length>=7);
        for (const name of ["GroupsKeepMediaChatAndNotesSeparate","ModerationRevokesAccessAndChangesChannels",
            "BoardVotesNotesAndReactionsRespectOwnership","PlaybackAndUploadsFollowTheActiveGroup"])
            assert.ok(tests.some(test=>test.endsWith("ExpansionVideo"+name)),name);
        for (const flow of ["Pré-reunião · teste de dispositivos","Grupos no Chrome","Colaboração · prévia local",
            "Quadro e notas · traços","Apresentação · temporizador","Histórico somente para consulta"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const name of ["sala-grupos","sala-enquete-celular","sala-dispositivos","sala-bloqueios","sala-quadro","sala-video","chat-encerrado"])
            assert.ok(result.imagens.some(img=>img.arquivo===name+".png"),name);
    }
    if (slug==="oticas" && result.oticas) {
        for (const [key,value] of Object.entries({...stats,...expected})) assert.equal(result.oticas[key],value,key);
        assert.equal(result.regressaoDotNet.oticas.length,result.oticas.testesFocados);
        if(pages.includes("atendimento-dia")){
            for(const name of ["ReservesAdjacentSlotsAndReleasesCancelledBookings","ProtectsPinAndSynchronizesArrivalCallAndResult",
                "RejectsBlockedArrivalsAndCancelsBothRecords"])
                assert.ok(result.regressaoDotNet.oticas.some(test=>test.endsWith("ExpansionOpticsSchedule"+name)),name);
            assert.ok(result.navegador.some(line=>line.includes("Balcão de Óticas no Chrome") && line.includes("conclusão sincronizada")));
            for(const name of ["oticas-horarios","oticas-fila-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===name+".png"),name);
        }
        if(pages.includes("acompanhamento")){
            for(const name of ["OnlyPublishesAllowedFieldsAndKeepsEditVersion","RenewsOnceAndRevokesAfterDisableAndArchive",
                "ExpiryAndWrongKeyNeverCountAVisit","BindsOneOrderToItsClientAndRejectsStaleLinks","FollowsRemakeSaleAndReversal"])
                assert.ok(result.regressaoDotNet.oticas.some(test=>test.endsWith("ExpansionOpticsTracking"+name)),name);
            assert.ok(routes.some(row=>row.includes("/oticas/acompanhar")),"Página pública vinculada à matriz");
            assert.ok(result.navegador.some(line=>line.includes("Acompanhamento no Chrome") && line.includes("duas consultas sem sessão")));
            for(const name of ["oticas-acompanhamento","oticas-pedido-celular","oticas-link-revogado","oticas-retirada-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===name+".png"),name);
            const label=result.oticas.etiqueta;
            assert.equal(label.leitura,"Aprovada");
            assert.equal(label.largura,480);
            assert.equal(label.altura,480);
            for(const value of [label.sha256Pixels,label.sha256Link,label.sha256Log]) assert.match(value,/^[A-F0-9]{64}$/i);
        }
        for (const name of ["SaleReconcilesDashboardStockCreditCashAndCommission",
            "CreditBelongsToTheClientAndMustBeCurrentBeforeStockLeaves","ReceivableForecastCountsPartialPaymentOnlyOnce",
            "ChecksRepeatedItemsBeforeChangingStockAndRemembersTheirPrices","BirthdayAndAlertsRespectCalendarAndBranch"])
            assert.ok(result.regressaoDotNet.oticas.some(test=>test.endsWith("ExpansionOptics"+name)),name);
        if (routes.some(row=>row.includes("D-22 Devolver itens"))) {
            for (const name of [
                "RefundByLineRetainsPricesAndSettlesLastCentExactlyOnce",
                "CancellationRestoresOriginalCreditsAndOnlyReversesCollectedCash",
                "CancellationProtectsSettledOrRefinancedInstallments",
                "ExchangeTracksConsumptionAndDoesNotRefundCash",
                "CancellationRebuildsServiceOrderReservationAndPermitsAnotherSale",
                "ReturnDoesNotCreateStockForServicesOrReverseSpentRewards",
                "ExchangeListSeparatesArchivedDraftsAndPaymentDates",
                "CancellationChecksLinkedFiscalDocumentBeforeStockChanges"])
                assert.ok(result.regressaoDotNet.oticas.some(test=>test.endsWith("ExpansionOptics"+name)),name);
            for (const flow of ["Estorno no Chrome","Devolução no Chrome","Comprovante no Chrome"])
                assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
            for (const png of ["oticas-comprovante","oticas-trocas-filtro","oticas-estorno","oticas-itens-devolucao",
                "oticas-devolucao-parcial","oticas-troca-celular","oticas-credito-celular"])
                assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        }
        assert.equal(result.oticas.consultasApi,pages.includes("otica-exemplo")?25:24);
        assert.equal(result.oticas.exportacoesCsv,pages.includes("otica-exemplo")?23:22);
        assert.ok(result.oticas.atalhos>=30);
        assert.ok(result.navegador.some(line=>line.includes("Painel de Óticas no Chrome") && line.includes("R$ 75,00")));
        for (const png of ["painel-oticas","painel-oticas-celular","oticas-vendas","oticas-estoque","oticas-caixa"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
        const previous=result.recuperacaoAnterior;
        assert.equal(previous.repetidaNestaRodada,false);
        assert.equal(previous.arquivo,result.regressaoDotNet.avaliacao ?
            "../../homologacao-sete-modulos-2026-12-14/operacao-frota/resultado.json" : "../operacao-frota/resultado.json");
        const original=await readFile(join(folder,previous.arquivo));
        assert.equal(sha256(original),previous.sha256);
        const saved=JSON.parse(original.toString().replace(/^\uFEFF/,"")).recuperacao;
        assert.equal(saved.reaplicacao,true);
        same(saved.produtos.map(p=>p.modulo),expansionProducts,"Recuperação de referência");
    }
    if (pages.includes("central-escritorio")) {
        const cases=result.regressaoDotNet.portalContabil;
        assert.equal(cases.length,6);
        for (const name of ["ExpansionOfficeInvitationRequiresConsentAndKeepsCompaniesSeparate",
            "ExpansionOfficeMessagesRespectOriginReplayAndRevocation",
            "ExpansionOfficePortfolioIsValidatedAgainAndCommittedOnlyOnce",
            "ExpansionOfficeSettlementReconcilesOnlyTheRemainderAndReversesTheJournal",
            "ExpansionOfficeCatalogCopiesForReviewAndPostsOnceAtTheAgreedPrice",
            "ExpansionOfficePreferencesAndBackupKeepBranchAndHistory"])
            assert.ok(cases.some(test=>test.endsWith(name)),name);
        assert.match(result.integridade.portalContabilFoco,/^[0-9A-F]{64}$/);
        for (const flow of ["Catálogo contábil no Chrome","Encontro no Chrome","Convite contábil no Chrome","Carteira no Chrome","Cópia contábil no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["contabil-central","contabil-catalogo","contabil-encontro-celular","contabil-compensado","contabil-convite","contabil-portal-celular","contabil-resposta","contabil-recuperacao"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
    }
    if (pages.includes("otica-exemplo")) {
        const cases=result.regressaoDotNet.implantacaoOtica;
        assert.equal(cases.length,4);
        for (const name of ["ExpansionSetupFiltersCardsAndRestoresDefaultsWhenArchived",
            "ExpansionSetupKeepsProfilesSeparateEvenForBranchAdministrators",
            "ExpansionSetupValidatesAddressAndBlocksDuplicateProfile",
            "ExpansionSetupSampleIsReadOnlyAndIndependentOfRealSales"])
            assert.ok(cases.some(test=>test.endsWith(name)),name);
        assert.match(result.integridade.implantacaoOticaFoco,/^[0-9A-F]{64}$/);
        for (const flow of ["Minha ótica no Chrome","Demonstração no Chrome"])
            assert.ok(result.navegador.some(line=>line.includes(flow)),flow);
        for (const png of ["oticas-inicio","oticas-preferencias","oticas-inicio-celular","oticas-exemplo"])
            assert.ok(result.imagens.some(image=>image.arquivo===png+".png"),png);
    }
    if (slug==="contabilidade") {
        for (const [key,value] of Object.entries({...stats,...expected})) assert.equal(result.contabilidade[key],value,key);
        const editable = forms.filter(r=>r.key!=="lancamentos");
        assert.equal(result.contabilidade.cadastrosEditaveisTestados,editable.length);
        if (!fullCrud) {
            const expectedCrud=editable.length + expansionProducts.length + (result.frota?.cadastrosEditaveisTestados??0);
            assert.equal(result.sinteseHttp.verificacoesCrud,expectedCrud);
            assert.equal(result.sinteseHttp.cadastrosDistintos,expectedCrud - 1);
        }
        assert.equal(result.regressaoDotNet.contabilidade.length,result.contabilidade.testesFocados);
    }
    console.log(slug+" · "+forms.length+" formulários · "+controls.length+" controles · "+routes.length+"/"+lines.length+" referências com rota");
}
assert.deepEqual(coverage,result.matriz,"Totais da matriz");
if(fullCrud) {
    assert.equal(result.sinteseHttp.verificacoesCrud,crudCount);
    assert.equal(result.sinteseHttp.cadastrosDistintos,editableCount);
    assert.equal(totals.formularios-editableCount,Object.keys(protectedForms).length);
    assert.ok(result.regressaoDotNet.oticas.some(name=>name.endsWith("ExpansionOpticsReceivesClinicalAccessOnlyThroughAGrantedTeamMembership")));
    assert.ok(result.regressaoDotNet.editais.some(name=>name.endsWith("ExpansionTenderOrdersTheCurrentPageAndRejectsUnknownCriteria")));
    assert.equal(result.editaisOnline.resultado,"Aprovado");
    if (result.regressaoDotNet.documentosTransporte) {
        assert.equal(result.editaisOnline.detalheIndisponivel,503);
        assert.match(result.editaisOnline.logDetalheSha256,/^[0-9A-F]{64}$/);
    }
    if (result.editaisOnline.primeiraConsultaAtas!==undefined) {
        assert.equal(result.editaisOnline.primeiraConsultaAtas,503);
        assert.match(result.editaisOnline.logInicialSha256,/^[0-9A-F]{64}$/);
    }
    console.log(crudCount+" ciclos de CRUD em "+editableCount+" cadastros distintos.");
}
if (result.recuperacao) {
    const data=result.recuperacao;
    same(data.produtos.map(item=>item.modulo),expansionProducts,"Módulos restaurados");
    assert.equal(data.versaoAnteriorSimulada,14);
    assert.equal(data.versaoFinal,15);
    assert.equal(data.reaplicacao,true);
    for(const module of data.produtos) {
        assert.ok(module.tabelas>0 && module.linhas>0 && module.chaves>0 && module.referencias>0 && module.objetos===1);
        assert.match(module.manifestoSha256,/^[0-9A-F]{64}$/);
    }
    assert.ok(data.produtos.some(item=>item.anexos>0));
    assert.match(data.checksumSha256,/^[0-9A-F]{64}$/);
    console.log(data.tabelas+" tabelas no ensaio de restauração e reaplicação.");
}
for (const [key,value] of Object.entries(totals)) assert.equal(result.sinteseHttp[key],value,key);
for (const [mode,active] of [["conjunto",all],["reversao",originalProducts]]) {
    const state = result.proxy[mode];
    same(state.catalogo,active,"Catálogo em "+mode);
    same(state.workers,active,"Serviços em "+mode);
    same(state.rotas.map(entry=>entry.modulo),all,"Rotas em "+mode);
    for (const route of state.rotas) {
        const code=active.includes(route.modulo)?200:404;
        assert.equal(route.saude,code,mode+" · saúde de "+route.modulo);
        assert.equal(route.login,code,mode+" · login de "+route.modulo);
    }
}
const run = result.regressaoDotNet;
assert.ok(run.total>0 && run.aprovados===run.total && run.falhas===0 && run.ignorados===0,"Regressão .NET");
if (rawFolder) {
    const hashes=result.integridade;
    const files={
        "compilacao-valida.log":hashes.compilacao,
        "frota-regressao-conjunta.log":hashes.logRegressao,
        "frota-http.log":hashes.logHttp,
        ...(hashes.httpInicial?{"armazem-data-400.log":hashes.httpInicial}:{}),
        "validacao-proxy.log":hashes.logProxy,
        "editais-online.log":result.editaisOnline.logSha256,
        ...(result.editaisOnline.logInicialSha256?{"pncp-atas-503.log":result.editaisOnline.logInicialSha256}:{}),
        "conjunto.log":hashes.logConjunto, "conjunto.json":hashes.estadoConjunto,
        "reversao.log":hashes.logReversao, "reversao.json":hashes.estadoReversao
    };
    const comparisons=new Set();
    async function readComparison(file,expected) {
        const raw=await readFile(join(rawFolder,file));
        assert.equal(sha256(raw),expected,"Comparativo alterado: "+file);
        comparisons.add(file);
        return raw.toString("utf8");
    }
    const legalRun=!!run.pesquisaJuridica;
    const focusedFile=module=>legalRun?"foco-chrome.log":module+"-chrome.log";
    if(legalRun){
        const name=focusedFile("advocacia");
        assert.ok([hashes.documentosChrome,hashes.notasChrome,hashes.ondasERotas].every(hash=>hash===hashes.consultasChrome));
        assert.equal(hashes.consultasHttp,result.editaisOnline.logSha256);
        Object.assign(files,{
            "leitura-chrome.log":hashes.leituraAlerta,"leitura-diagnostico.log":hashes.leituraCaminho,
            "leitura-depois.log":hashes.leituraLocal,"modelo-arquivo.log":hashes.modeloAmbiente,"modelos.log":hashes.modelosLocais
        });
        const get=path=>readFile(join(rawFolder,path),"utf8");
        const first=await readComparison(join("resultados","pesquisa-inicial.trx"),hashes.pesquisaAntes);
        const before=first.match(/<UnitTestResult\s[^>]*>/g)??[];
        const failed=before.filter(line=>line.includes('outcome="Failed"'));
        assert.equal(before.length,8);
        assert.equal(failed.length,1);
        assert.match(failed[0],/ExpansionResearchOabRequiresExactStateAndApprovedMonitoring/);
        assert.match(first,/A operação não está disponível para esta situação/);
        const previous=await get("leitura-chrome.log");
        assert.match(previous,/AssertionError.*documento-qa\.docx/);
        assert.ok((await get("leitura-diagnostico.log")).includes("O leitor local não concluiu"));
        const env=await get("modelo-arquivo.log");
        assert.ok(env.includes("KeyError: 'PATH'") && env.includes("PATH True status 0"));
        const tools=await get("modelos.log");
        for(const hash of ["6A1A2EB6D15622BF3C96857206351BA97E1AF16C30D7A74EE38970E434E9407E",
            "DCB76C6586FC06CBDAC6DD21F14CFD129CC4CDD9DCE19BF4FFA62E59CBE6E6D1"])
            assert.ok(tools.includes(hash));
        const flows=lines=>lines.map(line=>line.trim()).filter(line=>/^(Terceiros|Veículos|Leitura|Dúvidas) no Chrome ·/.test(line));
        const final=flows(result.navegador);
        assert.equal(final.length,4);
        for(const log of ["leitura-depois.log",name]){
            const session=(await get(log)).split(/\r?\n/);
            same(flows(session),final,"Pesquisa, veículos, leitura e conversa local · "+log);
            assert.ok(session.some(line=>line.startsWith("reversao · 8 entradas")));
        }
        console.log("Advocacia · fonte simulada, 14 testes, modelos locais e quatro fluxos coincidentes nos três ensaios.");
    }
    if(run.consultasPublicas){
        Object.assign(files,{
            [focusedFile("editais")]:hashes.consultasChrome,[legalRun?"editais-online.log":"oportunidades-http.log"]:hashes.consultasHttp,
            "filtros-antes.log":hashes.consultasAntes,"filtros-depois.log":hashes.consultasDepois,
            "menu-inicial.log":hashes.menuInicial,"grupo-antes.log":hashes.grupoAntes
        });
        const read=name=>readFile(join(rawFolder,name+".log"),"utf8");
        const chrome=(await read(legalRun?"foco-chrome":"editais-chrome")).split(/\r?\n/);
        const flows=lines=>lines.map(line=>line.trim()).filter(line=>/^(Ata|Exclusividade|Concorrência) no Chrome ·/.test(line));
        assert.equal(flows(chrome).length,3);
        same(flows(chrome),flows(result.navegador),"Consultas nos dois ensaios");
        assert.ok(chrome.some(line=>line.startsWith("reversao · 8 entradas")));
        const http=await read(legalRun?"editais-online":"oportunidades-http");
        assert.ok(http.includes("SIASGnet real · identificador confirmado") && http.includes("Portal público real · baixa concorrência"));
        assert.ok(http.includes("sete campos de oportunidades e seis entradas inválidas conferidas"));
        assert.match(await read("menu-inicial"),/_TenderNavigation\.cshtml.*error CS0103/);
        assert.match(await read("grupo-antes"),/400 !== 200/);
        assert.match(await read("filtros-antes"),/HTTP da fonte 403/);
        const after=await read("filtros-depois");
        assert.ok(!/\s(?:400|403|503)\s/.test(after));
        for(const key of ["me","baixa","recebendo","proximos","ultimos","todos"])
            assert.ok(after.split(/\r?\n/).some(line=>line.startsWith("?grupo="+key+"&buscar=true") && / 200 [1-9]/.test(line)),key);
        assert.ok(after.includes("Ata 200 true"));
        console.log("Editais · ata e filtros reais nos dois ensaios do Chrome, consulta HTTP, CSV e correções conferidos.");
    }
    if(run.documentosTransporte){
        files["editais-detalhe-503.log"]=result.editaisOnline.logDetalheSha256;
        const unavailable=await readFile(join(rawFolder,"editais-detalhe-503.log"),"utf8");
        assert.ok(unavailable.includes("PNCP indisponível no detalhe (503). Aviso, retorno com prazo e ordem e sequência do CSV conferidos."));
        assert.match(unavailable,/503 !== 200/);
        files[focusedFile("documentos")]=hashes.documentosChrome;
        files["motorista-chrome-antes.log"]=hashes.motoristaChromeAntes;
        const before=await readFile(join(rawFolder,"motorista-chrome-antes.log"),"utf8");
        assert.match(before,/Cannot read properties of null \(reading 'value'\)/);
        assert.match(before,/verifyDriver .*local-browser-driver\.mjs:16:/);
        assert.ok(before.includes("Administração logística no Chrome"));
        const isolated=(await readFile(join(rawFolder,focusedFile("documentos")),"utf8")).split(/\r?\n/);
        const flows=lines=>lines.map(line=>line.trim()).filter(line=>/^(CT-e|MDF-e|Faixas) no Chrome ·/.test(line));
        assert.equal(flows(isolated).length,3);
        same(flows(isolated),flows(result.navegador),"Documentos nos dois ensaios");
        assert.ok(isolated.some(line=>line.includes("reversao · 8 entradas")));
        console.log("Transporte · CT-e, MDF-e e faixas coincidem no Chrome focado e no conjunto.");
    }
    if(run.notasEscritorio){
        files[focusedFile("notas")]=hashes.notasChrome;
        const previous=await readComparison("notas-schema-antes.trx",hashes.notasAntes);
        const failures=(previous.match(/<UnitTestResult\s[^>]*>/g)??[]).filter(row=>row.includes('outcome="Failed"'));
        assert.equal(failures.length,1);
        assert.ok(failures[0].includes("ExpansionOfficeInvoiceValidatesDpsSignatureServiceAndRepeatedOperation"));
        assert.match(previous,/O XML da DPS é inválido/);
        const isolated=(await readFile(join(rawFolder,focusedFile("notas")),"utf8")).split(/\r?\n/);
        const flows=lines=>lines.map(line=>line.trim()).filter(line=>/^(Notas|Produtos) no Chrome ·/.test(line));
        assert.equal(flows(isolated).length,3);
        same(flows(isolated),flows(result.navegador),"Notas nos dois escritórios");
        assert.ok(isolated.some(line=>line.includes("reversao · 8 entradas")));
        console.log("Escritórios · DPS corrigida e três confirmações fiscais coincidem no Chrome isolado e no conjunto.");
    }
    if (hashes.automacaoFoco) {
        if(run.motorista){
            const shipment=await readComparison(join("resultados","romaneio-antes.trx"),hashes.romaneioInicial);
            const cases=shipment.match(/<UnitTestResult\s[^>]*>/g)??[];
            const failed=cases.filter(row=>row.includes('outcome="Failed"'));
            assert.equal(failed.length,1);
            assert.ok(failed[0].includes("ExpansionLogisticsReservesAndMovesOneLotThroughDelivery"));
            assert.match(shipment,/The collection contained 2 matching items/);
            const name=failed[0].match(/testName="([^"]+)"/)[1];
            assert.ok(run.logistica.includes(name));
            for(const suite of ["armazem-repeticao-1","armazem-repeticao-2","armazem-foco","frota-regressao-conjunta"]){
                const xml=await readFile(join(rawFolder,"resultados",suite+".trx"),"utf8");
                const passed=(xml.match(/<UnitTestResult\s[^>]*>/g)??[]).filter(row=>row.includes('testName="'+name+'"'));
                assert.equal(passed.length,1,suite);
                assert.ok(passed[0].includes('outcome="Passed"'),suite);
            }
            console.log("Romaneio · falha inicial conferida e o mesmo teste aprovado em três execuções específicas e na regressão.");
            files["motorista-vinculo.log"]=hashes.vinculoInicial;
            const issue=await readFile(join(rawFolder,"motorista-vinculo.log"),"utf8");
            assert.match(issue,/Error: Abrir \/motorista .*Este acesso está indisponível ou expirou/);
            assert.match(issue,/verifyDriver .*local-browser-driver\.mjs/);
        }
        const focusedChrome=run.motorista?focusedFile("motorista"):"ondas-e-rotas-chrome.log";
        files[focusedChrome]=hashes.ondasERotas;
        const isolated=(await readFile(join(rawFolder,focusedChrome),"utf8")).split(/\r?\n/);
        const waveLines=lines=>lines.map(line=>line.trim()).filter(line=>
            /^(Onda ·|Seleção em lote,|Dois rascunhos|Divergência, bloqueio|Cancelamento em tela|Três páginas,)/.test(line));
        const steps=waveLines(isolated);
        assert.equal(new Set(steps).size,14,"Etapas exclusivas do ensaio isolado de ondas");
        same(steps,waveLines(result.navegador),"Ondas no Chrome isolado e no conjunto");
        const special=run.motorista?["Motorista no Chrome","GPS no Chrome","Avisos no Chrome"]:["Rotas jurídicas no Chrome"];
        if(run.motorista)for(const page of ["Motorista","Avisos"])
            assert.ok(isolated.some(line=>line.startsWith(page+" no Chrome") && line.includes("atualização automática")),page);
        for (const flow of [...special,"conjunto · 15 entradas","reversao · 8 entradas"])
            assert.ok(isolated.some(line=>line.includes(flow)),flow);
        console.log("Ondas de separação · 14 verificações coincidem no Chrome isolado e no conjunto.");
        const closures=run.automacao.filter(name=>/ExpansionAutomation(TaskCloses|DockCheck)/.test(name));
        assert.equal(closures.length,2);
        for (const [stage,outcome] of [["antes","Failed"],["depois","Passed"]]) {
            const raw=await readComparison(join("resultados",stage+"-fechamentos.trx"),hashes[stage+"Fechamentos"]);
            const rows=raw.match(/<UnitTestResult\s[^>]*>/g)??[];
            assert.equal(rows.length,2);
            same(rows.map(row=>row.match(/testName="([^"]+)"/)[1]),closures,"Comparativo de fechamentos");
            assert.ok(rows.every(row=>row.includes('outcome="'+outcome+'"')));
            if(stage==="antes")assert.equal((raw.match(/<Message>Tonni\.Application\.InvalidData\s*:\s*Selecione o registro vinculado\.<\/Message>/g)??[]).length,2);
        }
        console.log("Comparativo de fechamento · duas falhas reproduzidas e os mesmos dois casos aprovados após a correção.");
    }
    if (hashes.httpInicial) {
        const raw=async file=>readFile(join(rawFolder,file),"utf8");
        assert.match(await raw("armazem-data-400.log"),/Cadastrar avaliacoes-equipe\s+400 !== 302/);
        assert.match(await raw("frota-http.log"),/Avaliação de equipe · data anterior recusada e data efetiva da entrega preservada no cadastro e na edição/);
    }
    if(result.oticas.etiqueta) files["oticas-qr.log"]=result.oticas.etiqueta.sha256Log;
    if(result.tentativaAnterior){
        files["inicial-conjunto.log"]=result.tentativaAnterior.sha256Conjunto;
        files["inicial-validacao-proxy.log"]=result.tentativaAnterior.sha256Proxy;
    }
    const suites={
        ...(legalRun?{
            "pesquisas-foco":[hashes.pesquisaJuridicaFoco,run.pesquisaJuridica.length],
            "duvidas-foco":[hashes.assistenteFoco,run.assistenteJuridico.length],
            "pesquisa-repeticao":[hashes.pesquisaDepois,run.pesquisaJuridica.length],
            "duvidas-inicial":[hashes.assistenteInicial,run.assistenteJuridico.length]
        }:{}),
        "frota-regressao-conjunta":[run.sha256Trx,run.total],
        "equipe-foco":[hashes.equipeFoco,run.equipe.length],
        "originais-foco":[hashes.originaisFoco,4],
        "transporte-foco":[hashes.transporteFoco,run.transporte.length],
        ...(hashes.consultasFoco?{"oportunidades-foco":[hashes.consultasFoco,run.consultasPublicas.length]}:{}),
        ...(hashes.documentosFoco?{"documentos-foco":[hashes.documentosFoco,run.documentosTransporte.length]}:{}),
        ...(hashes.notasFoco?{"notas-foco":[hashes.notasFoco,run.notasEscritorio.length]}:{}),
        ...(hashes.motoristaFoco?{"motorista-foco":[hashes.motoristaFoco,run.motorista.length]}:{}),
        ...(hashes.automacaoFoco?{"automacao-foco":[hashes.automacaoFoco,run.automacao.length]}:{}),
        ...(hashes.avaliacaoFoco?{"avaliacao-foco":[hashes.avaliacaoFoco,run.avaliacao.length]}:{}),
        ...(hashes.diarioFoco?{"diario-foco":[hashes.diarioFoco,run.diarioFiscal.length]}:{}),
        ...(hashes.dominioFoco?{"dominio-foco":[hashes.dominioFoco,run.dominio.length]}:{}),
        ...(hashes.recebimentoNfeFoco?{"recebimento-nfe-foco":[hashes.recebimentoNfeFoco,run.recebimentoNfe.length]}:{}),
        ...(hashes.portalContabilFoco?{"portal-contabil-foco":[hashes.portalContabilFoco,run.portalContabil.length]}:{}),
        ...(hashes.implantacaoOticaFoco?{"implantacao-otica-foco":[hashes.implantacaoOticaFoco,run.implantacaoOtica.length]}:{}),
        ...(hashes.depositanteFoco?{"depositante-foco":[hashes.depositanteFoco,run.depositante.length]}:{}),
        ...(hashes.centralFoco?{"central-recarga-foco":[hashes.centralFoco,run.recarga.length]}:{}),
        ...(hashes.escritorioFoco?{"escritorio-foco":[hashes.escritorioFoco,run.advocacia.length]}:{}),
        "frota-foco":[result.frota.sha256TrxFoco,run.frota.length],
        "oticas-foco":[result.oticas.sha256Trx,run.oticas.length],
        "editais-foco":[hashes.editaisFoco,run.editais.length],
    };
    for (const [group,initial,repeated,count] of [
        ["armazem",hashes.armazemFoco,hashes.repeticoesArmazem,run.armazem.length+run.logistica.length],
        ["salas",hashes.salasFoco,hashes.repeticoesSalas,9]
    ]) {
        suites[group+"-foco"]=[initial,count];
        for (const [i,hash] of repeated.entries()) suites[group+"-repeticao-"+(i+1)]=[hash,count];
    }
    for (const [name,expected] of Object.entries(files)) {
        const raw=await readFile(join(rawFolder,name));
        assert.equal(sha256(raw),expected,"Registro alterado: "+name);
    }
    for (const [name,[hash,count]] of Object.entries(suites)) {
        const raw=await readFile(join(rawFolder,"resultados",name+".trx"));
        assert.equal(sha256(raw),hash,"TRX alterado: "+name);
        const results=raw.toString().match(/<UnitTestResult\s[^>]*>/g) ?? [];
        assert.equal(results.length,count,"Quantidade de casos em "+name);
        assert.ok(results.every(row=>row.includes('outcome="Passed"')),"Resultado pendente em "+name);
        if(legalRun && /^(pesquisas-foco|pesquisa-repeticao|duvidas-foco|duvidas-inicial|frota-regressao-conjunta)$/.test(name)){
            const required=name.startsWith("pesquisa")?run.pesquisaJuridica:name.startsWith("duvidas")?run.assistenteJuridico:
                [...run.pesquisaJuridica,...run.assistenteJuridico];
            for(const test of required)assert.equal(results.filter(row=>row.includes('testName="'+test+'"')).length,1,name+" · "+test);
        }
    }
    console.log("Originais conferidos · "+Object.keys(files).length+" registros, "+Object.keys(suites).length+
        " TRX aprovados e "+comparisons.size+" TRX de comparação.");
}
assert.equal(result.compilacao.avisos,0);
assert.equal(result.compilacao.erros,0);
const files = (await readdir(folder)).filter(file=>file.endsWith(".png"));
assert.ok(files.length>0,"Capturas de tela ausentes");
same(result.imagens.map(img=>img.arquivo),files,"Capturas declaradas");
for (const item of result.imagens) {
    assert.equal(item.arquivo,basename(item.arquivo));
    const bytes = await readFile(join(folder,item.arquivo));
    assert.equal(bytes.toString("hex",0,8),"89504e470d0a1a0a");
    assert.ok(bytes.readUInt32BE(16)>0 && bytes.readUInt32BE(20)>0);
    assert.equal(sha256(bytes),item.sha256.toUpperCase(),"Captura alterada: "+item.arquivo);
    assert.ok(summary.includes("("+item.arquivo+")"),"Imagem sem link no relatório: "+item.arquivo);
}
console.log("Conferidos "+run.aprovados+" testes aprovados, "+totals.rotinas+" rotinas, "+totals.paginasComuns+
    " páginas comuns, "+files.length+" imagens e a reversão de "+all.length+" para "+originalProducts.length+" produtos.");
