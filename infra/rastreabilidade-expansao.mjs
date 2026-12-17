import { readFile, writeFile } from "node:fs/promises";
import { createContext, runInContext } from "node:vm";
import { expansionProducts } from "./products.mjs";

const output = new URL("../docs/rastreabilidade/expansao-inventario.md", import.meta.url);
const sources = new URL("../protótipo/js/novos/", import.meta.url);
const catalog = JSON.parse(await readFile(new URL("../src/Tonni.Modules/ExpansionCatalog.json", import.meta.url), "utf8"));
const publicTenderRoutes = {
    editais: "/editais/consulta",
    atas: "/editais/consulta?tipo=atas",
    contratos: "/editais/consulta?tipo=contratos",
};
// A fonte e a referência identificam a tela mesmo quando o título é genérico ou traduzido.
const reviews = new Map();
function review(slug, source, ids, key, scope, route) {
    for (const id of ids.split(" ")) {
        const ref = [slug, source, id].join("/");
        if (reviews.has(ref)) throw new Error("Revisão duplicada em " + ref);
        reviews.set(ref, { key, scope, route });
    }
}
// As páginas comuns ficam fora do catálogo de rotinas de cada produto.
function shared(route, scope, references) {
    for (const [slug, source, ids] of references)
        review(slug, source, ids, null, scope, "/" + slug + route);
}
shared("/conhecer?modo=demo#exemplos", "Demonstração guiada sem acesso às empresas, com dica de boas-vindas dispensável. A navegação não grava pedidos.", [
    ["logistica","dotcompany-transportadora","P-01 P-02"],
]);
shared("/conhecer?modo=demo#exemplos", "Exemplos públicos com avanço automático opcional e acesso à tela de entrada. A demonstração não abre uma sessão autenticada de terceiros.", [
    ["advocacia","painel-adv","P-01"], ["advocacia","judite","P-01"],
    ["contabilidade","dotcompany-contador","P-01"], ["contabilidade","orizon-gestao","P-02"],
    ["oticas","brnamgy","P-02"],
]);
shared("/conhecer", "Orientação sobre modalidades de consulta, acesso à busca pública e link para o PNCP. Comunicados e dados institucionais permanecem no portal oficial.", [
    ["editais","pncp","P-01"],
]);
shared("/conhecer#exemplos", "Apresentação de Óticas, exemplos de atendimento, laboratório, estoque, venda e retirada. Inglês opcional nas cenas. Não reproduz vídeos ou marcas de terceiros.", [
    ["oticas","brnamgy","P-01"], ["oticas","linceia","P-06"], ["oticas","oculara","P-06"],
    ["oticas","optichub","P-01"], ["oticas","vizum","P-06"],
]);
shared("/conhecer#recursos", "Recursos do catálogo local pesquisáveis por nome. A avaliação depende da configuração do ambiente.", [
    ["oticas","optichub","P-02"],
]);
shared("/conhecer#planos", "Planos e preços configurados por instalação. Valores simulados apenas na homologação. Sem contratação automática.", [
    ["oticas","be-focus","P-01"], ["oticas","linceia","P-05"],
]);
shared("/login", "Entrada por credenciais e atalhos para demonstração e recuperação. O modo de exemplo usa o tour, sem credenciais compartilhadas.", [
    ["oticas","fragasoft","P-02"],
]);
shared("/experimentar", "Avaliação opcional de 14 dias, com empresa nova, nome, e-mail e aceite. Senha e confirmação depois de validar o e-mail. Não exige telefone nem acessa empresas existentes.", [
    ["oticas","linceia","P-01"], ["oticas","oculara","P-01"], ["oticas","optichub","P-04"], ["oticas","vizum","P-01"],
]);
shared("/experimentar?etapa=confirmar", "Confirmação por link individual com validade de 24 horas e reenvio na etapa anterior. A confirmação abre uma empresa isolada. Mensagens de teste entregues em disco local.", [
    ["oticas","linceia","P-07"], ["oticas","oculara","P-07"], ["oticas","vizum","P-07"],
]);
shared("/experimentar", "Avaliação de escritório por e-mail, com conferência dos dígitos do CNPJ e retenção apenas do final na assinatura. Sem consulta oficial nem vínculo a escritório preexistente.", [
    ["contabilidade","fullcontab","P-01"],
]);
shared("/assinatura", "Administração da matriz, preferência de cobrança, solicitação de exportação ou encerramento e retirada com histórico. Não há coleta de dados de cartão, cobrança ou exclusão automática.", [
    ["logistica","wms-pro","S-23"],
]);
shared("/assinatura", "Plano, prazo de avaliação, solicitação de proposta ou contato e histórico da empresa. Não há contratação externa.", [
    ["advocacia","fragasoft","S-27"], ["contabilidade","orizon-gestao","S-15"],
]);
shared("/assinatura", "Previsão por quantidade de clientes e faixa configurável, com possibilidade de simulação. Não representa uma fatura emitida.", [
    ["contabilidade","dotcompany-contador","S-16"],
]);
shared("/login", "Entrada por usuário e senha com link para recuperação. Os módulos da expansão oferecem a apresentação antes do acesso. A criação de empresas de avaliação exige habilitação em Óticas ou Contabilidade.", [
    ["logistica", "wms-pro", "P-01"], ["advocacia", "fragasoft", "P-01"],
    ["oticas", "linceia", "P-02"], ["oticas", "oculara", "P-02"], ["oticas", "vizum", "P-02"],
    ["oticas", "optichub", "P-05"], ["contabilidade", "orizon-gestao", "P-01"],
    ["recarga", "agl-recarga", "P-01"], ["recarga", "linkchargehub", "P-01"],
]);
shared("/login", "Autenticação por usuário e senha da equipe. Acesso Google e cadastro individual do motorista pendentes.", [
    ["recarga", "apostol-csms", "P-01"],
]);
shared("/esqueci-a-senha", "Solicitação de recuperação por identificador. Envio e uso do link fora do ensaio.", [
    ["oticas", "linceia", "P-03"], ["oticas", "oculara", "P-03"], ["oticas", "vizum", "P-03"],
]);
shared("/conta", "Senha atual, nova senha e confirmação. O teste apenas abriu o formulário.", [
    ["contabilidade", "fullcontab", "S-39"],
]);
shared("/conta/perfil", "Nome de exibição, e-mail de acesso somente para leitura, telefone e unidade preferida. Senha em Segurança da conta. O teste abriu os formulários sem alterar o usuário. Perfil próprio de motorista, nomes separados e exclusão do perfil seguem pendentes.", [
    ["recarga", "apostol-csms", "S-06"],
]);
shared("/conta", "Alteração de senha disponível na conta. Exclusão da conta pendente.", [
    ["logistica", "drivvo", "S-19"],
]);
shared("/equipe/convites/novo", "Convite por nome, e-mail, perfil, filiais e permissões. O convidado define a própria senha. Envio fora do ensaio.", [
    ["contabilidade", "fullcontab", "S-43"], ["advocacia", "fragasoft", "S-44"],
    ["advocacia", "painel-adv", "S-20"], ["oticas", "fragasoft", "S-40"],
]);
shared("/equipe", "Busca, filtros por filial, perfil e situação, consulta das permissões e edição conforme o vínculo. Perfis específicos da origem ainda requerem comparação.", [
    ["advocacia", "fragasoft", "S-23"], ["advocacia", "painel-adv", "S-08"],
    ["oticas", "fragasoft", "S-22"], ["oticas", "linceia", "S-39"],
]);
shared("/chamados", "Busca por texto e situação. Formulário com assunto, categoria, prioridade, descrição e anexos. Envio e tutoriais da origem fora do ensaio.", [
    ["advocacia", "fragasoft", "S-25 S-61"], ["oticas", "fragasoft", "S-56 S-57"],
]);
shared("/configuracao/aparencia", "Logotipo PNG, nome em exibição, descrição e cor. Os demais dados da empresa ficam na administração. Alteração do logotipo fora do ensaio.", [
    ["advocacia", "fragasoft", "S-26"],
]);
shared("/configuracao/aparencia", "Logotipo e apresentação da empresa. Parâmetros de armazenagem, emissão fiscal, SEFAZ e certificado pendentes.", [
    ["logistica", "wms-pro", "S-24"],
]);
shared("/administracao", "Nome e documento da organização, acesso às filiais e à equipe. Assistente de configuração inicial, endereço completo, contatos e plano da ótica pendentes.", [
    ["oticas", "vizum", "D-02"],
]);
shared("/administracao", "Dados da empresa, equipe e convites, perfis e permissões. Segurança e plano de contas em telas separadas. Backup e preferências da origem pendentes.", [
    ["contabilidade", "fullcontab", "S-24"],
]);
shared("/administracao", "Razão social e CPF ou CNPJ da empresa. Nome fantasia e contatos comerciais do escritório pendentes.", [
    ["contabilidade", "fullcontab", "S-38"],
]);
shared("/auditoria", "Consulta dos eventos gerais da filial por intervalo e resultado, paginação e CSV. Faltam filtros de entidade, ação e texto e a integração do histórico detalhado das operações do armazém.", [
    ["logistica", "wms-pro", "S-20"],
]);
const filterScope = "Filtro de texto no objeto, órgão e identificador da página consultada. A pesquisa em todas as páginas fica pendente.";
review("editais", "compras-gov-br", "S-03 S-08", "editais", filterScope);
review("editais", "compras-gov-br", "S-04", "editais", "Objeto, município, órgão e processo na página, período de publicação, modalidade e UF. Faltam seleção múltipla e catálogos de materiais e serviços.");
review("editais", "pncp", "S-02", "editais", "Palavra-chave, situação publicada e prazo de propostas encerrado na página consultada. O fim do prazo não indica o encerramento do processo. Faltam os demais filtros nacionais.");
review("editais", "portal-de-compras-publicas", "S-02", "editais", "Objeto, número de processo, órgão, município, UF, situação, prazo e modalidade. Realização e julgamento pendentes. A busca textual abrange a página carregada.");
review("editais", "portal-de-compras-publicas", "S-03", "editais", "Ordenação do portal por mais recentes ou antigos. Os recortes Próximos dias e Últimos 30 dias são classificações independentes.", "/editais/consulta/oportunidades");
review("editais", "portal-de-compras-publicas", "S-07", "editais", "Texto da situação na fonte e prazo de propostas separados. Sem equivalência automática entre etapas de diferentes portais.");
review("editais", "compras-gov-br", "S-07", "editais", "Cinco partes hexadecimais, colagem, limpeza e consulta ao SIASGnet. O link só aparece após conferir o identificador no documento devolvido. A ata abre na fonte oficial.", "/editais/consulta/ata-sessao");
review("editais", "portal-de-compras-publicas", "S-04", "editais", "Filtro Exclusivo ME aplicado pelo portal e marcação por processo, com objeto, processo, órgão, UF, município, ordenação, páginas e CSV. A classificação pertence à fonte.", "/editais/consulta/oportunidades?grupo=me");
review("editais", "portal-de-compras-publicas", "S-05", "editais", "Filtro de baixa concorrência informado pelo portal, com busca combinada, ordenação, paginação e CSV. Sem estimativa própria do número de participantes.", "/editais/consulta/oportunidades?grupo=baixa");
review("editais", "portal-de-compras-publicas", "S-01", "editais", "As 27 UFs e a lista dependente de municípios do portal. A troca de UF limpa a cidade anterior.", "/editais/consulta/oportunidades");
review("editais", "portal-de-compras-publicas", "S-08", "editais", "Período de publicação. Os demais critérios de busca avançada precisam de revisão.");
review("editais", "portal-de-compras-publicas", "S-09", "editais", "Objeto enviado ao portal com o número de processo, o comprador, a UF, a cidade e a classificação. A exportação é da página exibida.", "/editais/consulta/oportunidades");
review("editais", "portal-de-compras-publicas", "S-06 S-10", "editais",
    "Itens e documentos da contratação correspondente no PNCP. Faltam os procedimentos de impugnação do portal.",
    "/editais/consulta/{taxId}/{year}/{sequence}");

review("logistica", "wms-pro", "S-52", "importacoes-nfe", "Consulta exata de chave com 44 dígitos e verificador. Busca restrita ao acervo da filial. Download externo pela Sefaz pendente.");
review("logistica", "wms-pro", "S-53", "importacoes-nfe", "XML processado com conferência da assinatura, destinatário e protocolo local, listagem paginada, download e reprocessamento. O envio à conferência cega admite até 50 itens em unidades inteiras. A aprovação lança a contagem física.");
review("logistica", "dotcompany-transportadora", "S-25", "ler-etiquetas", "Código manual ou por leitor de teclado, SKU, GTIN, lote, palete e endereço por filial. Câmera via BarcodeDetector quando disponível. O teste usa vídeo e reconhecimento simulados. Validar o equipamento físico.");
review("logistica", "dotcompany-transportadora", "S-29", "rastreio-documentos", "Rastreio pelos documentos de entrada, CT-e, NF-e ou MDF-e ligados ao romaneio. Filtros, três visualizações, atualização com pausa, CSV e impressão. O histórico é local e depende do lançamento dos eventos.");
review("logistica", "wms-pro", "S-21 S-25 S-26 S-28 S-29", "guia-armazem", "Guia com busca, capítulos e atalhos por permissão. Fundamentos, organização do espaço e cadastros iniciais.");
review("logistica", "wms-pro", "S-36 S-43", "guia-armazem", "Orientação sobre bloqueios, quarentena, NF-e e cancelamentos. Não comprova a execução de quarentena manual ou de operações fiscais externas.");
review("logistica", "wms-pro", "S-46 S-47 S-48 S-49", "guia-armazem", "Ajuda de auditoria, configuração e portal, glossário e roteiro da entrada à cobrança.");
review("logistica", "wms-pro", "S-84", "auditoria-logistica", "Detalhes por filial, autor e ação. Alterações de campos antes e depois com proteção de dados pessoais. Sem reconstrução retroativa de campos.");
review("logistica", "wms-pro", "S-86 S-87", "portal-depositante", "Acesso individual por link com validade e revogação. Indicadores, estoque por lote e produto, filtros e exportação por depositante.");
review("logistica", "wms-pro", "S-88", "solicitacoes-portal", "Cliente consulta pedidos e envia solicitações pelo portal ou CSV. A aprovação do armazém valida a disponibilidade e cria o pedido para separação.");
review("logistica", "wms-pro", "S-89 S-90 S-91", "portal-depositante", "Consulta das entradas, agenda de docas e expedição do cliente, por período. Sem edição de movimentações pelo cliente.");
review("logistica", "wms-pro", "S-92 S-93", "portal-depositante", "Movimentações, validade, devoluções e CSV. Preços, serviços aprovados e faturas dependem de autorização financeira no vínculo.");
review("logistica", "drivvo", "S-04 S-10", "preferencias-frota", "Unidades de volume e rendimento e antecedência de revisão por prazo e distância. Configuração por filial. Idioma, moeda e data no padrão brasileiro.");
review("logistica", "drivvo", "S-20", "cadastro-fiscal", "Identificação, inscrições, endereço e contato financeiro por filial. Validação local de formato, sem transmissão ao fisco.");
review("logistica", "drivvo", "S-21", "arquivos-logistica", "Tamanho, tipo, origem e download dos anexos dos registros ativos por filial, com filtros e CSV. Sem cotas do provedor.");
review("logistica", "wms-pro", "S-08", "pedidos", "A separação começa na ficha do pedido ou pela liberação de uma onda. A fila de conferência independente fica em Conferência de saída.");
review("logistica", "wms-pro", "S-09 S-40", "ondas", "Seleção, reserva conjunta, consolidação por endereço, recontagem e cancelamento verificados no navegador.");
review("logistica", "wms-pro", "S-22", null, "Permissões por vínculo e filial. O perfil Técnico com a permissão de conferência de saída exige a retirada de Operações e Relatórios. Formulário de convite conferido. Envio e último acesso pendentes.", "/logistica/equipe");
review("logistica", "wms-pro", "S-41", "conferencia-saida", "Pedido individual ou em onda com dupla conferência. O conferente informa lote e quantidade sem consultar a previsão. Validar o leitor físico no ambiente de destino.");
review("logistica", "wms-pro", "S-31", "conferencia-cega", "Previsão manual, contagem independente, divergência, recontagem, recusa e aprovação com entrada por lote e palete. Importação por XML pendente.");
review("logistica", "wms-pro", "S-32", "estoque", "Alocação posterior do lote em uma localização.");
review("logistica", "wms-pro", "S-34", "estoque", "Saldos por lote. FIFO ou FEFO automático na importação de pedidos com SKU cadastrado. Na ficha manual a escolha do lote é explícita.");
review("logistica", "wms-pro", "S-33 S-51", "devolucoes", "Devolução por romaneio entregue. O total devolvido do lote fica limitado à quantidade entregue.");
review("logistica", "wms-pro", "S-39", "pedidos", "Reserva ao separar o pedido ou liberar a onda. Baixa física na confirmação da entrega.");
review("logistica", "wms-pro", "S-50", "recebimento", "Entrada manual com saldo imediato. Para conferir a descarga antes do lançamento, use Conferência cega.");
review("logistica", "wms-pro", "S-59 S-62", "movimentacoes", "Consulta de movimentações, lote e quantidade. Revisar o histórico completo por endereço e usuário.");
review("logistica", "wms-pro", "S-63", "pedidos", "Um lote por pedido, com referência, data, quantidade e instruções. Faltam múltiplos itens por SKU ou GTIN, dados estruturados do destinatário e da NF-e.");
review("logistica", "wms-pro", "S-12 S-70 S-71", "produtos", "SKU, EAN, unidade, NCM, limites de estoque, embalagem, peso, cubagem, curva ABC, FIFO ou FEFO e vida útil. Busca paginada. Faltam alertas automáticos de reposição.");
review("logistica", "wms-pro", "S-14 S-73", "fornecedores", "Documento, razão social, fantasia, inscrição, endereço e contato. Vínculo opcional no recebimento. Sem consulta cadastral externa.");
review("logistica", "wms-pro", "S-15 S-74", "transportadoras", "CNPJ ou CPF, inscrição, RNTRC, endereço, IBGE e contato. Seleção no recebimento, na doca e no romaneio. Validação de formato local.");
review("logistica", "wms-pro", "S-16 S-75 S-76", "armazens", "Código, nome, descrição e capacidade em paletes. Endereços vinculados por filial. Capacidade informativa.");
review("logistica", "wms-pro", "S-17", "importar-planilha", "Modelos CSV e Excel, prévia e confirmação em lote. Seis cadastros e pedidos em UTF-8 ou XLSX sem fórmulas, até 200 linhas e 3 MB.");
review("logistica", "wms-pro", "S-64", "importar-planilha", "Pedidos por depositante e SKU cadastrado. Lote opcional. FIFO ou FEFO divide a quantidade em pedidos por lote. Prévia sem reserva e conferência de saldo na confirmação.", "/logistica/gestao/importar-planilha?tipo=pedidos");
review("logistica", "wms-pro", "S-65", "pedidos", "A ficha mostra quantidade, situação, onda e histórico das conferências. Vincular NF-e, discriminar atendimento parcial por item e cancelar pedido já separado permanecem pendentes.");
review("logistica", "wms-pro", "S-66", "pedidos", "Gerar romaneio usa o pedido separado, o veículo, o destino e a transportadora opcional. Faltam rascunho com vários itens, volumes, pesos e valor fiscal por item.");
review("logistica", "wms-pro", "S-67", "entregas", "A confirmação da entrega identifica o recebedor e baixa a reserva. Faltam alteração de data, cancelamento da saída, impressão e NF-e de retorno.");
review("logistica", "wms-pro", "S-80", "relatorio", "Posição física, reservas e saldo livre por lote. Faltam filtro por depositante e extrato cronológico.");
review("logistica", "wms-pro", "S-82", "auditoria-logistica", "Consulta de eventos por ficha, autor, ação, rotina e período. Exportação CSV por filial.");

// A conferência é local. O retorno informado não constitui autorização da autoridade fiscal.
review("advocacia","fragasoft","S-21","central-emissao","Caixa fiscal com busca, status, período, cliente, tipo, número, valor, retorno, resumo mensal e CSV. Os e-mails ficam em rascunho para revisão do escritório.");
review("advocacia","fragasoft","S-43","notas-escritorio","Cadastro por cliente de NFS-e, NF-e, NFC-e ou fatura. Ações de conferência, erro, revisão e registro de número, protocolo, data e cancelamento externo. A autorização não é gerada pelo Core.");
review("advocacia","fragasoft","S-60","emitentes-notas","Modo e ambiente, CNPJ, regime, serviço, ISS, gateway e contatos. Leitura temporária do certificado com prova de chave e validade. Sem instalação de A1, senha de gateway armazenada, envio mensal automático ou autorização fiscal.");
review("contabilidade","dotcompany-contador","S-13","central-emissao","Busca de empresas, filtro de pendências e NFS-e rápida com estabelecimento selecionado. Verificação da DPS assinada em homologação depende do XSD configurado. Retorno do emissor informado à parte.");
review("contabilidade","orizon-gestao","S-08","central-emissao","Caixa por empresa, estabelecimento e mês, notas abertas e canceladas, valores separados por ambiente, impressão e CSV. O painel financeiro permanece separado. Certificado na ficha do emitente. Sem transmissão ou cancelamento automático.");
review("contabilidade","orizon-gestao","S-17","notas-escritorio","Assistente com quatro verificações, emitente, ambiente, série, destinatário, produtos, transporte, desconto, resumo, observações e rascunho. Conferência de XML de NF-e de MG ou DPS com recursos do servidor em homologação. Emissão externa.");
review("advocacia","fragasoft","S-24","dados-sensiveis","Acesso administrativo. O relato do cliente fica oculto na listagem e só aparece na ficha selecionada após confirmação. Sem senha secundária ou bloqueio de campos nas demais telas.");
review("advocacia","fragasoft","S-28","config-escritorio","Preferências locais de atendimento e recebimento. A chave Pix é informativa. Não há integração com banco.");
review("advocacia","fragasoft","S-37 S-54","equipe","Cadastro administrativo de colaborador com contato e perfil de trabalho. As permissões de login continuam no Core.");
review("advocacia","fragasoft","S-45","variaveis-escritorio","Inclusão e manutenção de variáveis próprias do escritório. Sem interpolação automática em arquivos externos.");
review("advocacia","fragasoft","S-62","menu-escritorio","Visibilidade de atalhos por perfil. Ocultar uma seção não concede nem revoga acesso.");
review("advocacia","fragasoft","S-63","email-proprio","Remetente da filial, verificação TXT, teste local, proposta de honorários e histórico. O Core exige administrador da unidade e da matriz como equivalente ao proprietário. DNS público e entrega externa fora do ensaio.");
review("oticas","fragasoft","S-53","menu-loja","Visibilidade por loja e operador, herança, prévia na visão geral e restauração. A ocultação preserva as permissões de acesso.");
review("oticas","fragasoft","S-54","email-proprio","Remetente da filial, verificação TXT, teste local e proposta a partir de orçamento válido. A entrega externa e o DNS público ficam fora do ensaio.");
review("oticas","fragasoft","S-55","regua-pix","Chave protegida por filial, antecedência, fila manual por saldo, QR e código Pix estático. O operador decide o envio. Sem agendamento, conciliação bancária ou baixa automática.");
review("oticas","fragasoft","D-04","regua-pix","Cobrança de títulos por Pix, propostas com remetente verificado em email-proprio e atalhos por loja e operador em menu-loja. Testes locais com dados fictícios, sem envio externo ou pagamento.");
shared("/esqueci-a-senha", "A origem abriu uma página 404. No Core o link de Óticas permitiu solicitar recuperação com identificação fictícia e retornar ao login. Entrega e uso do link fora do ensaio.", [["oticas","optichub","P-06"]]);
review("advocacia","fragasoft","S-57","contas-escritorio","Contas com saldo inicial e vínculo ao caixa. O fechamento consolida também o caixa geral. Conferência manual do total do extrato.");
review("advocacia","fragasoft","S-58","planilhas-escritorio","Consulta por competência e download de XLSX com resumo, contas e movimentos. Sem envio ao contador.");
review("advocacia","fragasoft","S-59","config-fechamento","Empresa, contador e regras de classificação por descrição. Aplicadas na apuração local da competência.");
review("advocacia","judite","S-02","painel-conversas","Conversas e respostas locais ligadas ao trabalho do escritório. Sem assistente de IA ou mensageria externa.");
review("advocacia","judite","S-04","visao-escritorio","Visão unificada de pendências, tarefas e avisos conforme acesso. Não reproduz respostas geradas por IA.");
review("advocacia","judite","S-05","caixa-entrada","Consulta interna por situação e urgência, com acesso à ficha de origem. Sem sincronização com e-mail.");
review("advocacia","judite","S-06 S-10","projetos","Acompanhamento ou contrato, instruções, anexo, lembrete e conversa. Redação e análise do documento são manuais.");
review("advocacia","judite","S-13","agentes-escritorio","Agente interno com responsável, instruções, base e contexto opcionais. Preparação por modelo, sem geração por IA.");
review("advocacia","judite","S-14","fluxos-escritorio","Associação entre agente, habilidade e fontes opcionais. A execução produz uma proposta para revisão, sem encadear serviços de terceiros.");
review("advocacia","judite","S-15","rotinas-escritorio","Projeto, pedido, próxima data e intervalo. A equipe dispara a rotina vencida e o sistema avança para o próximo ciclo futuro. Sem execução em segundo plano.");
review("advocacia","judite","S-16","conjuntos-escritorio","Dados em linhas de chave e valor, com validação de duplicatas. Variáveis disponíveis no modelo. Sem importação de conjuntos externos.");
review("advocacia","judite","S-17","apps-escritorio","Aplicativo de um fluxo com categoria e descrição. A equipe prepara uma proposta ligada a um projeto. Sem instalação de aplicativos externos.");
review("advocacia","judite","S-18","bases-escritorio","Conteúdo e referência de consulta do escritório. O modelo pode usar o texto. Os anexos não são interpretados automaticamente.");
review("advocacia","judite","S-19","tabelas-escritorio","Regras configuráveis por linha para prioridade e prazo em dias corridos. A proposta depende da linha selecionada. Sem planilha programável.");
review("advocacia","judite","S-20","habilidades-escritorio","Modelo de tarefa ou minuta com variáveis validadas. Substituição em uma passagem, sem execução de código ou ferramentas externas.");
review("advocacia","judite","S-21","contextos-escritorio","Texto versionado pelo escritório, com anexo para consulta e associação ao agente. Sem extração automática de arquivos.");
review("advocacia","judite","S-30","revisoes-escritorio","Fila de revisão com conversa, anexos, ajustes, recusa e aprovação explícita. Só a aprovação gera uma tarefa ou libera o texto. Sem voz ou IA.");
review("advocacia","judite","S-31","execucoes-escritorio","Histórico pesquisável por situação, propostas, decisões e vínculos com origem e resultado, limitado aos registros autorizados.");
review("advocacia","fragasoft","S-14","mapa-atendimentos","Ordens abertas por título, cliente, endereço e data. Projeção local dos pontos informados na ordem. As pendências de localização permanecem na lista.");
review("advocacia","fragasoft","S-15","roteiro-atendimentos","Bases por unidade, data opcional, veículos, provedor e otimizador. Prévia heurística local, sem alterar horários. Google Maps depende de chave no servidor e confirmação administrativa. Provedor testado apenas com respostas simuladas.");
review("advocacia","judite","S-26 S-29","carteira-clientes","Etapa e situação independentes, filtros combináveis, retorno e movimentação pela ficha do cliente. Exportação sem relato.");
review("advocacia","judite","S-28","resumo-semanal","Consulta pela data de referência, com tarefas e lembretes da semana. Sem envio automático do resumo.");
review("advocacia","painel-adv","S-04","acompanhamento-processos","Monitoramentos ativos e correspondências por cliente, processo, início e termo nas publicações do Core. Não consulta tribunal.");
review("advocacia","painel-adv","S-07","avisos","Avisos internos com texto, destaque de urgência e aprovação. Sem disparos por canal externo.");
review("advocacia","painel-adv","S-09","aprovacoes","Revisão administrativa de aviso e monitoramento, com recusa motivada, correção e reenvio.");
review("advocacia","painel-adv","S-10","advogados","Inscrição por UF, e-mail e consulta pela OAB. Sem validação junto ao conselho.");
review("advocacia","painel-adv","S-12","processos","Nome, CPF/CNPJ e OAB por UF na filial. Pesquisa externa por conector configurado com confirmação. A fonte externa foi simulada no ensaio.", "/advocacia/pesquisas/terceiros");
review("advocacia","painel-adv","S-23","processos","Processo, cliente, CPF/CNPJ e histórico por cliente. Retorno informado ou conector da filial testado em simulação. Sem acesso real à base de trânsito.", "/advocacia/pesquisas/veiculos");
review("advocacia","painel-adv","S-13","processos","IA local opcional, conversa com prévia, cliente e processo, documentos, OCR e transcrição. Imagens com texto, sem interpretação visual geral ou leitura do DOC legado. O conteúdo exige revisão profissional.", "/advocacia/escritorio/duvidas");
review("advocacia","painel-adv","S-19","monitoramentos","Cadastro vinculado ao cliente e advogado, processo opcional, revisão, pausa e retomada. Observa somente as publicações locais.");
review("advocacia", "fragasoft", "S-13 S-38", "documentos", "Arquivo na ficha de documento de um processo. Falta uma central geral de anexos por origem.");
review("advocacia", "fragasoft", "S-02", "painel-prazos", "Calendário, filtros por categoria, responsável, processo, tipo e cliente, seis faixas, impressão e acesso às fichas. Avisos externos à equipe pendentes.");
review("advocacia", "fragasoft", "S-03", "custo-hora", "Cenários salvos com 12 parâmetros, custo da hora, referência e estimativa do caso. Impressão pelo navegador. Compartilhamento externo pendente.");
review("advocacia", "fragasoft", "S-05 S-30 S-47", "agenda", "Prazos, audiências e diligências com revisão manual da data, hora, local, dados da intimação, conferente, vínculo à publicação e conclusão ou cancelamento com histórico. Envio externo pendente.");
review("advocacia", "fragasoft", "S-07 S-32 S-49", "honorarios", "Contrato, periodicidade, parcelas com numeração automática, baixa parcial ou integral, programação e pagamento de repasses. Emissão de NFS-e e envio externo pendentes.");
review("advocacia", "fragasoft", "S-09 S-34 S-51", "ordens-atendimento", "Serviço, cliente, data e hora, local, valor, observações, anexo, execução, conclusão e cancelamento. Foto por arquivo, sem acesso direto à câmera.");
review("advocacia", "fragasoft", "S-11 S-36 S-53", "fornecedores", "Busca, inclusão e edição de fornecedor com nome, documento, WhatsApp, segmento e cidade. Vínculo a contas a pagar e repasses.");
review("advocacia", "fragasoft", "S-17 S-39", "cobrancas", "Cobrança avulsa com cliente, referência, meio, valor, vencimento, baixa local e estorno. Sem geração de Pix ou boleto bancário.");
review("advocacia", "fragasoft", "S-18 S-40", "receber", "Títulos avulsos ou gerados pelo contrato, recebimento parcial, saldo, comprovante interno no caixa e estorno. Régua Pix e emissão de NFS-e pendentes.");
review("advocacia", "fragasoft", "S-19 S-41", "pagar", "Fornecedor, descrição, valor, vencimento e situação. Pagamentos parciais ou integrais, repasses de honorários, cancelamento e estorno.");
review("advocacia", "fragasoft", "S-20 S-42", "caixa", "Entradas, saídas, sangrias e baixas vinculadas. Extrato com saldo acumulado. Movimento confirmado exige estorno com contrapartida.");
review("advocacia", "painel-adv", "S-06", "financeiro", "Histórico de 12 meses, recebimentos e repasses por responsável do contrato com estornos por mês, títulos e cobranças abertas por cliente.");
review("contabilidade", "dotcompany-contador", "S-01 S-04 S-05 S-17", "convites-contabeis", "Relação por empresa, direção do convite, aceite individual, autorizações, renovação e revogação. A entrega do link é manual.");
review("contabilidade", "dotcompany-contador", "S-06", "importar-carteira", "CSV em UTF-8 para até cem empresas novas, conferência antes de gravar e convites opcionais. Sem substituição de cadastros anteriores.");
review("contabilidade", "dotcompany-contador", "S-07", "mensagens-contabeis", "Mensagens por empresa e permissão, resposta pelo escritório e retorno no portal. Sem disparo externo.");
review("contabilidade", "dotcompany-contador", "S-65", "central-escritorio", "Consulta do vínculo e acesso ao painel e às rotinas contábeis conforme a empresa e as permissões.");
review("contabilidade", "fullcontab", "S-01", "guia-contabil", "Guia pesquisável com exemplos e acessos às rotinas do escritório no Core.");
review("contabilidade", "fullcontab", "S-40", "copias-contabeis", "Cópia protegida da filial com prévia e recuperação de cadastro compatível arquivado. Restauração integral do banco permanece na administração técnica.");
review("contabilidade", "fullcontab", "S-42", "preferencias-contabeis", "Datas, casas decimais, tamanho da lista e regime inicial das novas empresas da filial.");
review("contabilidade", "orizon-gestao", "S-04 S-06 S-07", "central-escritorio", "Seleção de empresa e acessos de trabalho, cadastros e administração por permissão. A assinatura comercial continua separada.");
review("contabilidade", "orizon-gestao", "S-18", "encontros", "Títulos da mesma empresa, conferência de saldos, compensação parcial ou integral, partida opcional e estorno vinculado.");
review("contabilidade", "orizon-gestao", "S-19", "catalogo-contabil", "Cadastro por empresa, código, item, serviço ou produto, NCM, contas e cópia para revisão.");
review("oticas", "linceia", "S-01 S-02 D-01 D-04", "primeiros-passos", "Configuração em duas etapas por usuário e filial com sugestão de endereço local para a administração, perfil, prioridade e personalização do menu e dos indicadores. Preserva o cadastro oficial.");
review("oticas", "linceia", "D-02", "painel-loja", "Primeiros passos, venda semanal, vendedores, períodos mensais, alertas e acesso ao estoque sem giro conforme permissões.");
review("oticas", "linceia", "D-03", "otica-exemplo", "Exemplos isolados de balcão, agenda e estoque em modo de leitura, sem alterar a loja.");
review("oticas", "vizum", "D-01", "painel-loja", "Configuração inicial, prioridades, atalhos, metas e alertas por atividade e acesso do usuário.");
review("contabilidade","dotcompany-contador","S-12","saude-fiscal","Carteira por competência, resultado do Diário, obrigações vencidas, notas sem lançamento e acesso ao balancete e à importação. A prioridade usa regras internas documentadas. Sem análise por IA ou consulta oficial.");
review("contabilidade","dotcompany-contador","S-14","prontidao-fiscal","Relação de clientes ordenada por preenchimento de cinco grupos de dados, cadastro e validade informada do A1. A conferência do cadastro não equivale a validar o certificado ou a autorização do emissor.");
review("contabilidade","dotcompany-contador","S-43 S-45 S-49 S-51 S-53","notas-diario","O botão Importar das NFs no Diário abre as notas do cliente e da competência. Permite cadastro, XML de NF-e modelo 55, revisão e contabilização com débito, crédito, histórico, data, valor, documento e estorno. Sem captura automática na SEFAZ.");
shared("/portal-contabil","Acesso com convite aceito. O contador com permissão de consulta e de XML confirma o e-mail autorizado para baixar o ZIP da competência. Restrito às NF-e importadas para essa empresa. A apresentação da demonstração da origem fica fora do fluxo.",[["contabilidade","orizon-gestao","P-03"]]);
review("contabilidade", "dotcompany-contador", "S-15", "obrigacoes", "Cadastro por empresa, competência e data. Calendário fiscal automático pendente.");
review("contabilidade", "fullcontab", "S-02", "painel-contabil", "Receitas, despesas e resultado de até 12 meses, ações rápidas, contas mais movimentadas do último mês e lançamentos recentes. Os saldos bancários têm origem nos extratos ativos.");
review("contabilidade", "fullcontab", "S-04 S-27", "lancamentos", "Empresa, período, histórico, documento, centro, débitos, créditos, totais e detalhe. Estorno por contrapartida com a hierarquia original.");
review("contabilidade", "fullcontab", "S-05", "relatorios-contabeis", "Atalhos para balancete, DRE, balanço, diário, razão, impostos, encerramento e obrigações. A consulta de obrigações abre o calendário cadastral.");
review("contabilidade", "fullcontab", "S-08 S-30", "terceiros", "Tipo, pessoa, nome, fantasia, documento, inscrição, contato, endereço, observações e empresa opcional. Busca e filtros. O vínculo no título exige papel e empresa compatíveis.");
review("contabilidade", "fullcontab", "S-09 S-31", "centros", "Empresa, código, descrição, centro pai e nível de 1 a 5. Validação de ciclos e vínculo do centro ao lançamento da mesma empresa.");
review("contabilidade", "fullcontab", "S-10 S-11", "financeiro", "A pagar e a receber na mesma lista, com empresa, tipo, terceiro, vencimento, documento, valor e situação. Liquidação integral, conciliação e reabertura após retirada do vínculo.");
review("contabilidade", "fullcontab", "S-12 S-32", "contas-bancarias", "Empresa, tipo, código, nome, saldo inicial, agência, conta, saldo calculado e consulta do extrato. Um título conciliado não movimenta duas vezes o saldo.");
review("contabilidade", "fullcontab", "S-13 S-50", "conciliacao", "Movimento manual por empresa e conta com crédito ou débito, descrição, data, identificador e valor. Filtros, vínculo ao título compatível e desconciliação com justificativa.");
review("contabilidade", "fullcontab", "S-15", "impostos", "Memória de cálculo mensal por empresa a partir da base, alíquota e deduções informadas. A confirmação gera uma obrigação. Regras automáticas por regime e transmissão fiscal pendentes.");
review("contabilidade", "fullcontab", "S-19 S-37", "provisoes", "Tipo, descrição, data base, valor estimado, vencimento, conta e observações por empresa. Geração do lançamento com contrapartida de passivo e estorno pelo diário.");
review("contabilidade", "fullcontab", "S-20", "encerramento", "Empresa, exercício, receitas, despesas e custos, resultado e quantidade de competências fechadas. Não executa lançamento de transferência de resultado.");
shared("/chamados", "Busca por texto e situação e formulário com assunto, descrição, prioridade e anexos. Filtros por mídia, captura de tela, gravação de áudio e confirmação de remoção de dados sensíveis da origem pendentes.", [
    ["contabilidade", "fullcontab", "S-23 S-25"],
]);
review("contabilidade", "fullcontab", "S-26", "lancamentos", "Partida inicial em cada lado e até 48 adicionais em contas analíticas distintas. Débitos e créditos precisam coincidir. O sistema conserva os vínculos hierárquicos e inverte cada partida no estorno.");
review("contabilidade", "fullcontab", "S-33", "importacoes", "CSV e TXT em UTF-8 separados por ponto e vírgula, até 500 movimentos. Prévia, confirmação, prevenção de duplicidade e cancelamento integral sujeito às conciliações e competências fechadas.");
const books = "Filtros de empresa e datas, CSV e Excel. PDF pela impressão do navegador. A validação formal dos demonstrativos continua pendente.";
review("contabilidade", "fullcontab", "S-44", "balancete", "Subtotais pelo plano de contas de cada lançamento, separados dos totais gerais. " + books);
review("contabilidade", "fullcontab", "S-45", "dre", "Receita, despesa, custo e resultado por conta e competência. " + books);
review("contabilidade", "fullcontab", "S-46", "balanco", "Saldos iniciais, movimento e posição final de ativo, passivo, patrimônio e resultado acumulado. " + books);
review("contabilidade", "fullcontab", "S-47", "diario", "Lançamentos em ordem de data com contrapartidas, histórico, conta e centro. " + books);
review("contabilidade", "fullcontab", "S-48", "razao", "Conta opcional, saldo anterior, débito, crédito e saldo por movimento. " + books);
review("contabilidade", "fullcontab", "S-49", "relatorio-impostos", "Valores confirmados por data de vencimento e situação da obrigação, com cálculo manual. " + books);
review("contabilidade", "dotcompany-contador", "S-02 S-66", "painel-contabil", "Carteira com empresa, CNPJ, contagem de notas, obrigações e conciliações pendentes. Períodos de 1, 3, 6 ou 12 meses. Separação por modelo fiscal, certificado, notificações e assistente da origem pendentes.");
review("contabilidade", "orizon-gestao", "S-02 S-03 S-09", "painel-contabil", "Saldo dos extratos, projeção com títulos em aberto, vencidos, pendências de conciliação e evolução mensal do resultado. Sem encontro de contas, emissão, cancelamento fiscal ou análise automática.");
review("contabilidade", "orizon-gestao", "S-05 S-10", "relatorios-contabeis", "Acesso aos demonstrativos com filtros por empresa e período. Plano de contas e centros pelo menu. Faltam parametrizações específicas e apresentação executiva da origem.");
review("contabilidade", "orizon-gestao", "S-11", "dre", "Receitas, despesas e resultado por competência e classificação, com CSV e Excel. Tendência pelo painel. Faltam visões salvas, separação por contraparte, arquivo Domínio e apresentação.");
review("contabilidade", "orizon-gestao", "S-14", "terceiros", "Listagem e ficha de clientes e fornecedores, contatos, endereço, inscrição, busca e empresa. Análise gerencial de qualidade da base pendente.");
review("contabilidade", "fullcontab", "S-34", "fiscal", "Registro de documento, tipo, data e valor. Escrituração e validação fiscal pendentes.");
review("oticas", "linceia", "D-31", "compras", "Entrada de produto e lançamento em estoque. Leitura fiscal do XML pendente.");
review("advocacia","fragasoft","S-01","financeiro","Histórico de 12 competências, recebimentos, repasses e atraso por cliente. Etapa e situação disponíveis na carteira. Sem avaliação geral da saúde da empresa.");
review("advocacia","fragasoft","S-16","fechamento-escritorio","Prévia mensal por conta com classificação, documento, conferência do saldo global e planilha. Fechamento gerencial interno, sem escrituração fiscal.");
review("advocacia","fragasoft","S-56","fechamento-escritorio","Fechamento com trava de lançamentos retroativos e reabertura administrativa em ordem inversa. Anexo mensal e exportação, sem conciliação automática com bancos.");
review("advocacia","fragasoft","S-22","financeiro","Impressão pelo navegador de recebimentos, repasses e valores em aberto. Extrato e agenda em consultas próprias. Faltam o conjunto completo de impressos e os modelos PDF da origem.");
review("advocacia","painel-adv","S-01","painel-prazos","Correspondência restrita ao calendário de prazos próximos por responsável e processo. Faixas até 7 e de 8 a 30 dias. Sem recorte fixo de 14 dias ou indicadores de desempenho por advogado.");
const opticView = (ids,key,scope) => review("oticas","ssotica",ids,key,scope);
opticView("S-110","trocas","Trocas e créditos na empresa e filial ativas. Situação, nome, data da troca ou do uso. O histórico diferencia consumo e restituição. A visão de apagados conserva os rascunhos arquivados.");
review("oticas","oculara","D-22","vendas","Devolução por linha e quantidade, motivo, rateio dos ajustes e estoque apenas de produtos controlados. Estorno local ou crédito de troca. Crediário e créditos aplicados têm restrições próprias.");
review("oticas","oculara","D-23","vendas","Cancelamento integral de venda confirmada com motivo, recomposição de estoque e reserva de OS, restituição de créditos e contrapartida de caixa ou cancelamento das parcelas intactas.");
review("oticas","linceia","D-22","vendas","Comprovante não fiscal, itens, cobrança, créditos, cashback e valor atualizado após devoluções. Impressão ou PDF do navegador em A4 ou bobina de 80 mm com preferência local.");
review("oticas","linceia","D-23","vendas","Exige 15 caracteres quando há documento fiscal vinculado. Bloqueia situação fiscal não regularizada. Recalcula a base de comissões e faz a reversão local sem cancelar documentos ou pagamentos em provedores.");
opticView("S-01","painel-loja","Competência, mês anterior, mesmo mês do ano anterior, 12 meses e meta da loja. Títulos abertos, em atraso e a vencer, pós-venda, aniversários, OS e estoque. Receitas vencidas somente com permissão clínica. Alertas pela data atual da unidade.");
opticView("S-53","pdv","Busca por SKU, código de barras ou nome e início da venda com o produto escolhido. Vinculação de OS pronta do mesmo cliente. Importação geral de documentos pendente.");
opticView("S-54","vendas","Itens com quantidade, preço e ajustes da linha. Descontos e acréscimos gerais em valor e percentual. O histórico conserva os preços da confirmação.");
opticView("S-55","vendas","Crédito do cliente dentro da validade e da filial antes da cobrança. Baixa à vista ou parcelas no crediário. Pagamento combinado entre vários meios e autorização externa pendentes.");
opticView("S-69","estoque","Físico, reservado, disponível e mínimo por produto ativo da filial. Movimentos e validade em consultas vinculadas.");
opticView("S-76","etiquetas","Pesquisa, preço, SKU e código como texto. Impressão pelo navegador. Layout de impressora e geração de barras pendentes.");
opticView("S-83","movimentos","Pesquisa de produto, grupo, datas e tipo. Movimento físico e reserva em colunas separadas.");
opticView("S-100","fluxo-financeiro","Movimentos realizados e saldos pendentes por dia, semana, mês ou ano, com filtros e CSV. Sem consolidação entre empresas.");
opticView("S-101","resultado","Resultado de caixa por plano, intervalo e conta, sem transferências internas, suprimentos ou sangrias. Projeção pelos saldos em aberto. Impressos específicos pendentes.");
opticView("S-116","produtos-vendidos","Unidades e valores históricos dos itens com pesquisa, grupo, produto e intervalo. Não atribui vendas antigas cujo produto não pode ser identificado.");
opticView("S-117","produtos-sem-giro","Dias desde a última venda identificada, grupo, busca e saldo físico. Não inclui produtos sem estoque.");
opticView("S-118","receitas-vencidas","Autorização clínica, validade por intervalo e opção de ocultar substituídas por receita ativa mais recente.");
opticView("S-119","aniversarios","Por intervalo e nome, inclusive virada de ano. No ano não bissexto usa 28 de fevereiro para nascidos no dia 29.");
opticView("S-120","relatorio-vendas","Filtros de período, vendedor e meio. Agrupamento por dia, mês, vendedor ou meio. Líquido da venda separado do crédito consumido e do valor a cobrar.");
opticView("S-121","extrato-financeiro","Lançamentos confirmados, conta, plano, caixa, período e busca. Acumulado limitado ao filtro.");
opticView("S-122","relatorio-estoque","Posição atual, custo cadastral, entradas e saídas por intervalo, grupo, fornecedor, disponibilidade e CSV. Sem reconstituição de custo histórico.");
opticView("S-123","relatorio-caixas","Detalhes, resumo diário por caixa e consolidações por data e meio de pagamento. Lançamentos sem sessão aparecem no conjunto da filial.");
opticView("S-124","relatorio-pagar","Situação, vencimento, conta, documento, fornecedor, descrição e ordenação. Filtros de período por vencimento.");
opticView("S-125","relatorio-receber","Situação, vencimento, conta, cobrança, cliente, descrição e ordenação. O saldo parcial alimenta o fluxo previsto.");
opticView("S-126","livro-receitas","Ordens com receita, por registro, entrega prevista ou efetiva. Requer acesso clínico e operacional. Perda, cancelamento e impresso legal pendentes.");
opticView("S-128","relatorio-comissoes","Simulação por equipe e mês, com regra de venda ou recebimento. Sem liquidação de folha e sem validação de todos os critérios de rateio.");
opticView("S-129","validade-produtos","Produto ativo com saldo físico, grupo, intervalo, vencidos ou próximos 30, 60 e 90 dias. Validade cadastral, sem segregação por lote.");
review("oticas","be-focus","S-01","painel-loja","Agenda, tarefas, OS prontas e em atraso e estoque mínimo. Os alertas levam à lista e à ficha. Sem classificação especial de urgência.");
review("oticas","be-focus","S-02","painel-loja","Atalhos do painel e grupos do menu lateral para clientes, vendas, estoque, relatórios e equipe. Sem réplica da presença nem do contato do fornecedor.");
review("oticas","brnamgy","S-01","painel-loja","Vendas, recebíveis, retiradas, prazos e aniversários da filial escolhida. Sem frequência da equipe ou consolidação de todas as lojas.");
review("oticas","fragasoft","S-01","painel-loja","Cobranças, recebimentos, alertas e atalhos. Margem, diagnóstico da empresa e segmentação por situação de cliente pendentes.");
review("oticas","fragasoft","S-14","fluxo-financeiro","Movimentos por mês, recebimentos, despesas e saldo. CSV por intervalo. Sem fechamento formal ou pasta de documentos.");
review("oticas","linceia","S-03 S-100","painel-loja","Vendas mensais, aniversários e estoque mínimo. Produtos vendidos e sem giro nos relatórios. Primeiros passos, recuperação de clientes e rankings da origem pendentes.");
review("oticas","oculara","D-01","painel-loja","Vendas de hoje, OS em aberto, prontas e em atraso pela data prometida, produtos abaixo do mínimo da filial.");
review("oticas","oculara","D-31","extrato-financeiro","Entradas por intervalo e meio no extrato. Valores em aberto e vencidos no painel. Sem atalhos de períodos fixos ou gráfico diário.");
review("oticas","fragasoft","S-06","acompanhamento","Lista e busca por descrição, cliente ou código, etapa, previsão, acessos, edição, exclusão e etiqueta. O link individual está disponível na ficha.");
review("oticas","fragasoft","S-29 S-50","acompanhamento","Criação e edição com cliente obrigatório, ordem opcional, etapa manual ou sincronizada, prazo, saldo, aviso e observação interna. Código e contagem gerados pelo sistema.");
review("oticas","fragasoft","D-02","acompanhamento","Link individual, QR imprimível, expiração, revogação e atalhos para preparar o aviso. O envio depende de confirmação no aplicativo de e-mail ou WhatsApp.");
review("oticas","vizum","D-08","atendimento-dia","Disponibilidade por profissional e intervalo, conflito de cliente ou profissional, chegada, ordem da fila e conclusão vinculada. Regras adotadas localmente, sem acesso à configuração do fornecedor.");
review("oticas","vizum","D-15","acompanhamento","Acesso por link da OS. A loja controla primeiro nome e saldo. Etapa, código do pedido, previsão e recado público ficam disponíveis sem receita, custo ou ficha completa.","/oticas/acompanhar");
review("oticas","vizum","D-11","vendas","Confirmação à vista, crediário e uso de crédito. Divisão entre múltiplos meios, boleto e processamento bancário pendentes.");
review("oticas","vizum","D-24","painel-loja","Comparativos por competência, produção e acesso a relatórios de vendas, resultado de caixa e comissões. Margem, ticket e avaliação da equipe pendentes.");
review("oticas", "ssotica", "S-75", "compras", "Lançamentos e estornos independentes em estoque e contas a pagar.");
review("oticas", "ssotica", "S-93", "receber", "Baixa parcial e destinação do saldo. Conferir as opções de distribuição entre parcelas.");

review("recarga", "agl-recarga", "S-07", "configuracoes-rede", "Carga manual em dinheiro ou por e-mail, tarifa por kWh, saldo negativo opcional, valores de Pix e manutenção. A medição exige confirmação do dispositivo. Sem comando remoto ou Pix bancário.");
review("recarga", "linkchargehub", "S-14", "comunicados", "Rascunho, tipo, idioma, assunto do dicionário, capa anexada, publicação, retirada, filtros e confirmação de leitura. A contagem registra confirmações, sem rastrear visitantes únicos.");
review("recarga", "linkchargehub", "S-15", "versoes-rede", "Cadastro por plataforma, número da versão, notas, publicação e retirada. Uma versão vigente por aplicativo e plataforma na filial. Sem instalação nem distribuição pelas lojas.");
review("recarga", "linkchargehub", "S-16", "retornos-rede", "Protocolo, estação, contato, tipo, envio, resposta, reabertura, histórico e filtros. O autor acompanha o próprio atendimento e a administração responde na filial.");
review("recarga", "linkchargehub", "S-17", "parametros-rede", "Operadora, contato, adicional de rede, carbono, alerta de estado e carga manual. Meios e valores em meios-rede, com referência de cofre e confirmação local de comprovante. Sem credenciais de pagamento, liquidação externa ou apuração tributária.");
review("recarga", "linkchargehub", "S-18", "guia-rede", "Guia interno da rede com acesso às rotinas autorizadas, da configuração à conciliação.");
review("recarga", "linkchargehub", "S-19", "guia-ocpp", "Guia de identificação, autorização, início, medição e encerramento via OCPP 1.6 JSON. OCPP 2.0.1 e validação física pendentes.");
review("recarga", "linkchargehub", "S-29", "menu-rede", "Diretório, página ou atalho por perfil, destino, visibilidade e ordem. O menu respeita as permissões existentes e ocultar um link não revoga acesso.");
review("recarga", "linkchargehub", "S-30", "dicionarios-rede", "Tipos, códigos, descrições, ordem, situação e CSV filtrado de itens. O comunicado fixa o assunto na publicação. Leitura direta da base local, sem cache administrativo.");
review("recarga", "agl-recarga", "S-01", "sessoes", "Consulta por período, inclusive hoje e ontem, motorista, estação, conector e situação. Sem avanço de dia por seta.");
review("recarga", "agl-recarga", "S-02", "operacao", "Disponibilidade, reserva, conector em uso, atualização e último horário notificado via OCPP. Conectividade física pendente.");
review("recarga", "agl-recarga", "S-03 S-08", "relatorio", "Período livre e atalhos mensais, consumo por estação, bruto, descontos, recebido e saldo. Impressão ou PDF pelo navegador. Validar o PDF do fornecedor.");
review("recarga", "agl-recarga", "S-04", "motoristas", "Cadastro, e-mail, grupo, telefone, status, vínculos e extrato. O filtro por e-mail está no extrato e no histórico de recargas.");
review("recarga", "agl-recarga", "S-10", "mapa-rede", "Filtro por plug e disponibilidade, tarifa por kWh e solicitação com estação e conector preenchidos. Início pelo dispositivo.");
review("recarga", "apostol-csms", "S-01 S-07", "mapa-rede", "Busca por nome, código ou endereço, disponibilidade e plug. Posições por coordenadas e distância local sob solicitação. Mapa viário e área individual do motorista pendentes.");
review("recarga", "apostol-csms", "S-02", "sessoes", "Início, duração, leituras, consumo, valor e vínculo à cobrança. Consulta por operador e filial. Portal individual do motorista pendente.");
review("recarga", "apostol-csms", "S-03", "movimentos-carteira", "Créditos, reservas, pagamentos e estornos pelo financeiro. Cartão identificador da rede. Cadastro de cartão bancário e crédito via adquirente pendentes.");
review("recarga", "apostol-csms", "S-04", "faturas", "Vínculo ao motorista, vencimento, competência, valor e registro manual da baixa externa. Portal de faturas do motorista pendente.");
review("recarga", "apostol-csms", "S-05", "transacoes", "Cobrança por consumo, cupom, baixa de carteira ou referência externa, estorno e histórico de contrapartidas. Sem liquidação bancária.");
review("recarga", "linkchargehub", "S-01", "relatorio", "Consulta por intervalo, hoje, ontem, 7 ou 30 dias, mês atual ou anterior, ano e 12 meses.");
review("recarga", "linkchargehub", "S-02", "operacao", "Filtros por estação, código, plug, nome e situação. Tela cheia, modo escuro e atualização automática opcional a cada 30 segundos com os filtros aplicados.");
review("recarga", "linkchargehub", "S-03 S-21", "sessoes", "Busca por referência, transação OCPP, nome, e-mail, estação, conector, intervalo e situação. CSV e adicional de rede por kWh. Tributação e medições elétricas detalhadas pendentes.");
review("recarga", "linkchargehub", "S-04", "cupons", "Cadastro por código, valor, validade e limite de emissões. Concessão individual. Edição e exclusão disponíveis antes de emitir.");
review("recarga", "linkchargehub", "S-05", "emissoes", "Emissão por motorista com validade, valor, situação e uso na cobrança. Pesquisa pelo nome do motorista ou pelo código.");
review("recarga", "linkchargehub", "S-06", "grupos-motoristas", "Nome, situação, observações e vínculo do motorista ao grupo. Filtro da lista por nome.");
review("recarga", "linkchargehub", "S-07", "motoristas", "Nome, apelido, e-mail, telefone, grupo e inativação. Cartões, créditos, extrato e sessões vinculados. Filtro por gênero pendente.");
review("recarga", "linkchargehub", "S-08", "cartoes-recarga", "Identificador da rede, motorista e situação. Os créditos vinculados usam a carteira do titular. Importação e exportação em lote de cartões pendentes.");
review("recarga", "linkchargehub", "S-09", "saques", "Solicitação, favorecido, reserva, aprovação ou devolução do saldo com justificativa. Sem transferência bancária. Filtros de data e situação da fila pendentes.");
review("recarga", "linkchargehub", "S-10", "modelos-recarga", "Cadastro por nome, código, fabricante e situação, com vínculo ao conector. Busca da lista por nome.");
review("recarga", "linkchargehub", "S-11", "estacoes", "Nome, código, cidade, endereço, coordenadas, instruções e exportação CSV por nome na filial.");
review("recarga", "linkchargehub", "S-12 S-13", "conectores", "Estação, equipamento, modelo, plug, corrente, potência, tarifa e estado. Manutenção protegida quando há sessão. CSV filtrado com identificadores dos vínculos. Configuração remota pendente.");
review("recarga", "linkchargehub", "S-20", "transacoes", "Filtros por identificação, estação, conector, situação, período e motorista. CSV e acesso ao detalhamento.");
review("recarga", "linkchargehub", "S-22", "carteira", "Crédito vinculado ao motorista e ao cartão opcional, confirmação e estorno condicionados ao saldo. Exportação dos movimentos no extrato.");
review("recarga", "linkchargehub", "S-23 S-24", "baixas-recarga", "Recebimentos e estornos pela data da baixa, filtros, referência externa, exportação CSV e acesso à transação.");
review("recarga", "linkchargehub", "S-25 S-26", "relatorio", "Consumo por estação, intervalo anual ou livre, totais de cobranças por situação atual e detalhe de cada pedido. CSV filtrado. Receita de caixa em Recebimentos e estornos.");
review("recarga", "linkchargehub", "S-27", null, "Consulta por nome ou e-mail, filial, perfil e situação. Vínculos, permissões e convites. Importação, exportação e filtros por telefone e período pendentes.", "/recarga/equipe");
review("recarga", "linkchargehub", "S-28", null, "Consulta dos perfis e revisão das permissões por unidade. Cadastro de papéis arbitrários, filtros por chave e exportação pendentes.", "/recarga/perfis");

const fleet = (ids,key,scope) => review("logistica","dotcompany-transportadora",ids,key,scope);
fleet("S-04","painel-cte","Indicadores por situação, evolução mensal, perfil, ambiente, atalhos, CSV e impressão. Consulta de disponibilidade no portal externo. Sem transmissão fiscal.");
fleet("S-05 S-99","conhecimentos","Lista e ficha de CT-e. Busca, edição, duplicação e atalho para filtros, tabela, grade, cartões, pausa, impressão e CSV no painel. Os retornos externos são informados.");
fleet("S-06","conhecimentos","Prévia de CT-e modelo 57. NF-e importada ou chave digitada, participantes, percurso, tomador, valores, tributos informados, carga e vínculo opcional ao romaneio, motorista e veículo. Sem autorização ou DACTE oficial.");
fleet("S-07","faixas-cte","Ano, perfil e série, faixa inclusiva, justificativa e protocolo externo. Bloqueios locais contra sobreposição e números já usados. Sem pedido de inutilização à SEFAZ.");
fleet("S-08","perfil-cte","Perfil do estabelecimento, ambiente, série, número anterior, CST, alíquota, CFOP por destino, natureza, RNTRC, modal, serviço e texto complementar. Requer emissor externo.");
fleet("S-13","painel-mdfe","Evolução mensal, situação, filtros e atalhos. A autorização e o encerramento refletem o retorno externo informado. Disponibilidade consultada no portal externo.");
fleet("S-14","manifestos","Escolha da carga própria com NF-e ou frete de terceiros com CT-e autorizado, conferência de vínculos, placa, ambiente e emitente. Sem transmissão.");
fleet("S-15 S-100","manifestos","Listagem, pesquisa, detalhe, pendências, cancelamento e encerramento informados, com formatos de exibição e CSV no painel. Não consulta eventos oficiais.");
fleet("S-16","perfil-mdfe","CNPJ, ambiente de homologação ou produção, série, número anterior, RNTRC, operação, tipo de transportador, modal, unidade de peso e observação do manifesto.");
fleet("S-103","conhecimentos","Prévia em rascunho com identificação, percurso, participantes, documentos, veículo, condutor, valores e impostos. Cópia sem protocolos. Emissão externa, sem assinatura nem transmissão pelo Core.");
fleet("S-21","acessos-motorista","Acesso individual com validade, substituição e revogação. Em /logistica/motorista, exibe entregas de hoje, demais rotas, atualização e saída. Avisos dependem da permissão e do navegador aberto.");
fleet("S-22","rotas-ao-vivo","Rota gerada no despacho com motorista. Painel com busca, posições por veículo, idade do sinal, atualização, pausa, zoom, acesso à rota e configuração. Projeção local, sem cartografia viária.");
fleet("S-54","preferencias-entrega","Configuração por filial de fechamento, fila, velocidade, parada, fator de percurso, base, previsão, mensagens e interrupção de avisos. Publicação no portal. O resumo de segunda requer compartilhamento manual no WhatsApp. A rota do romaneio é distinta da viagem com odômetro.");
fleet("S-55","rastreadores-gps","URL, token protegido por veículo, cópia, teste de conexão e POST de placa ou identificador com latitude e longitude. Rejeita posição inválida ou antiga. O ensaio usou dados simulados. Falta validar o equipamento físico.");
fleet("S-09","painel-ordens","Oficina e transporte por entrada, cliente, placa, situação e tipo. Tabela, cartões, Kanban, indicadores, impressão e CSV. Sem gráfico de evolução de vendas.");
fleet("S-10","ordens-oficina","Orçamento, aprovação, fila, ocupação de veículo e box, peças, checklist, entrega e fatura mensal. Comissão estimada, sem baixa física automática de peças ou emissão fiscal.");
fleet("S-11","servicos-oficina","Código, aplicação, categoria, unidade, preço, custo, duração, garantia, promoção com validade e pesquisa de serviços. Sem integração fiscal.");
fleet("S-18","ordens-transporte","Composição e aprovação de ordens, percurso, viagem e retorno, conclusão, entrega e fatura mensal local. Sem emissão externa de documentos de transporte.");
fleet("S-01 S-45","colaboradores-frota","Ficha com matrícula, papel, contato, ingresso, vínculo opcional com motorista e situação. A abertura de nova ficha não revelou todos os campos na origem. Permissões de equipe são concedidas separadamente.");
fleet("S-03","painel-equipe","Avaliações por pessoa, janela de 7, 30 ou 90 dias ou todo o histórico, média, NPS e variação contra o período anterior. Lançamento interno, sem envio de pesquisas.");
fleet("S-46 S-106","vales-frota","Registro, confirmação e estorno justificado por pessoa e referência. O vale confirmado entra uma única vez nos custos. Os campos do formulário de origem não estavam visíveis.");
fleet("S-47","acertos-equipe","Colaborador e intervalo, prévia de comissões e vales, fechamento, baixa e reversão. Saldo negativo representa devolução. Sem integração com folha de pagamento.");
fleet("S-49 S-107","pagamentos-parceiros","Previsão por transportadora, referência e viagem opcional. Pagamento, estorno e consulta no extrato. Ficha de origem sem campos observáveis. Não há transferência bancária.");
fleet("S-48 S-58","comissoes-frota","Cadastro avulso, por fatura emitida ou por recebimento identificado. Conferência de base e prévia, aprovação e cancelamento. Baixa e estorno pelo acerto. Campos de criação inferidos do fluxo.");
fleet("S-57","painel-comissoes","Mês e ano, evolução em seis meses, dez maiores por pessoa e detalhamento por data. Valores a receber excluem cancelamentos e estornos.");
fleet("S-59","acertos-equipe","Fechamento individual por período e histórico de baixa. O painel exporta o mês por pessoa, estado e origem em Excel. O acerto considera todas as origens aprovadas. Sem fechamento coletivo.");
fleet("S-60 S-108","regras-comissao","Regra ativa por origem, vigência, tipo e papel opcional, com percentual ou valor fixo. Seleção explícita e nova revisão quando a regra muda. Critérios originais de criação a confirmar.");
fleet("S-61 S-109","tipos-comissao","Tipo configurável, descrição, situação e vínculo com as regras. Sem pré-carga de tipos de outros segmentos. O formulário de origem não exibiu detalhes.");
fleet("S-62 S-63","painel-comissoes","Intervalo ou mês por pessoa, tipo, papel, origem e estado. Participação, quantidade, total, média e lançamentos com CSV filtrado e planilha.");
fleet("S-64","painel-comissoes","Ano pelo mês de referência, evolução de janeiro a dezembro, totais por tipo, distribuição por estado, ranking e agrupamento alternável. Valores por data da origem.");
fleet("S-65","painel-comissoes","Ranking de pessoas por mês ou histórico completo. Filtros por papel e situação. Canceladas e estornadas permanecem no detalhamento, fora da participação vigente.");
fleet("S-17 S-113","painel-transporte","Veículos em trânsito, vencimentos, custos, entregas no prazo, ocupação e 12 competências das faturas locais. Sem rastreamento ao vivo e sem receita fiscal externa.");
fleet("S-52","painel-transporte","Por competência, compara custos e faturas, custo por entrega, viagens por rota e motorista, distância estimada e realizada. Prazos e NPS usam apenas entregas com previsão e nota, respectivamente.");
fleet("S-66","painel-transporte","Posição atual da frota e alertas, meta mensal de custo e classificação por custo por km dos veículos com viagens concluídas. Sem atribuição automática de despesas gerais.");
fleet("S-20","modelos-rota","Cadastro reutilizável com origem, destino, paradas, horário, distância, duração e carga. A programação copia o roteiro e verifica conflitos de veículo e motorista. Sem cálculo geográfico.");
fleet("S-104","viagens","A programação gera a viagem a partir de um modelo. A referência de nova rota não exibiu campos suficientes para confirmar equivalência.");
fleet("S-34","conciliacao-armazenagem","Lista fretes e serviços por competência, cliente, busca e situação com CSV. O valor a faturar inclui todos os aprovados do cliente no mês. Sem conciliação bancária.");
fleet("S-35","regras-armazenagem","Regras vigentes por cliente e modalidade, com tarifa, mínimo e franquia. As quantidades são informadas no lançamento, sem apuração automática de ocupação.");
fleet("S-39 S-97","tabelas-frete","Tabela por cliente, período e trecho, com UF, município, região, valor fixo, km, peso, fator de cubagem, seguro e mínimo. Sem consulta externa e sem faixas progressivas.");
fleet("S-37 S-38","cotacoes","Prévia e aprovação com preço avulso ou tabela vigente. Peso cobrável pelo maior entre o peso real e o cubado. Critérios locais, sem emissão fiscal.");
fleet("S-53 S-56","faturas-transporte","Agrupa os serviços aprovados do cliente e mês, com prévia, emissão interna, recebimentos parciais, estorno e cancelamento. Sem cobrança bancária ou envio externo.");
review("logistica","wms-pro","S-01 S-85","painel-transporte","Atalhos, filas e ocupação atual. Posições, paletes em uso e lotes por depositante exigem acesso a clientes. Valor físico conhecido apenas com acesso financeiro. Locais avulsos fora do percentual.");
review("logistica","wms-pro","S-77 S-79","regras-armazenagem","Edição de valores e vigência sem troca de cliente ou modalidade. Sem sobreposição de regras ativas para a mesma combinação.");
review("logistica","wms-pro","S-44 S-78","faturamento","Serviço por competência com quantidade informada, franquia, mínimo e prévia. Aprovação libera a cobrança na fatura do cliente. Falta compor quantidade a partir das posições históricas.");
fleet("S-110","viagens","Editar a programação com período, veículo, condutor, rota, cliente, carga, passageiros e gastos. A situação e o odômetro mudam pelas ações de saída e retorno.");
fleet("S-111","viagens","A movimentação usa a mesma viagem. Data, hora, odômetro e observações de saída e retorno ficam nas ações correspondentes. Sem alteração retroativa dos registros confirmados.");
fleet("S-112","postos","Edição de posto, endereço, convênio, percentual, dia de fechamento e observações. Faltam o número do convênio e o vínculo do posto com um fornecedor cadastrado.");
fleet("S-26 S-27","armazens","Cadastro e consulta de unidades de armazenagem da filial, com descrição, capacidade e situação. Sem cálculo de cubagem disponível.");
fleet("S-28","enderecos","Endereço do armazém, zona, rua, módulo, nível, posição e capacidade. Uso na entrada, alocação e transferência de lotes.");
fleet("S-24","mapa-armazem","Painel parcial com ocupação atual e atalhos de unidades, endereços, recebimento e transferência. Ainda faltam permanência acima de 90 dias, retiradas solicitadas, avarias e estimativa de cobrança.");
fleet("S-33","mapa-armazem","Indicadores de endereços livres e ocupados, lotes com saldo e com reserva, atualizados ao aplicar filtros. O levantamento de origem não detalha outras métricas.");
fleet("S-30 S-105","mapa-armazem","Ocupação por endereço, filtro por depósito e situação, busca por zona, endereço, SKU ou lote, quantidades e reservas com CSV. Locais avulsos fora do cálculo. Sem atualização automática e PDF dedicado.");
fleet("S-02 S-68 S-102","motoristas","Cadastro por CNH com categoria, validade, contato, endereço, veículo, jornada e consentimento. O administrador mantém a ficha completa. Operadores consultam apenas nome e situação. Falta controle efetivo dos intervalos.");
fleet("S-40 S-69 S-101","frota","Dados de identificação, capacidade, compra, revisão, situação, odômetro e histórico. Fornecedor e centro de custo em texto. Sem telemetria.");
fleet("S-41 S-80","abastecimentos","Motorista, posto, combustível, volume, descontos e cupom. A confirmação atualiza o odômetro e fecha o ciclo se o tanque estiver cheio.");
fleet("S-42 S-86","multas","Registro de multa, indicação, recurso, desconto, parcela do condutor e pagamento interno. Acidentes em Sinistros. Sem envio ao órgão ou desconto em folha.");
fleet("S-43 S-83","manutencoes","Serviço, custo informado, categoria, oficina, OS, garantia e revisão por KM. Faltam itens de peças, mão de obra e integração com oficina.");
fleet("S-44 S-87","documentos-frota","Documento, emissão, referência, vencimento, juros, multas, descontos e pagamento interno. Apólices têm cadastro separado.");
fleet("S-50 S-95","resultado-frota","Custos e receitas por veículo, tipo, período e busca com CSV. Detalhe de médias na consulta de consumo. Falta conciliação com o financeiro geral.");
fleet("S-51 S-94","historico-frota","Histórico por veículo, período e tipo de movimento com acesso à ficha e CSV. Use o tipo Manutenção para serviços. Falta filtro por subtipo de manutenção.");
fleet("S-67","vencimentos-frota","Lembretes, prazos de documentos e seguros, multas, revisão por KM e, para administradores, CNH e exame. Janela de 30 dias e período livre.");
fleet("S-70 S-71","viagens","Período, motorista, veículo, reserva opcional, percurso, carga, gastos, tarifa e receita por KM no retorno. Saída exige CNH vigente e capacidade compatível.");
fleet("S-72 S-73","reservas-frota","Intervalos por veículo e motorista. O cadastro da viagem reutiliza a reserva. O motorista é obrigatório. Há cancelamento com justificativa.");
fleet("S-74 S-75","viagens","Saída e retorno por ações na viagem. Conferência de horários e odômetro, bloqueio de uso simultâneo e atualização da reserva vinculada.");
fleet("S-76 S-77","checklists","Veículo, motorista, modelo, momento, leitura, resultado geral e anexo. A aprovação de tipos obrigatórios condiciona a viagem. Falta inspeção individual por quesito.");
fleet("S-78 S-79","tipos-checklist","Momento, nome, ordem, instruções e obrigatoriedade para saída ou retorno. Ordem cadastrada sem reordenação automática.");
fleet("S-81 S-82","postos","Posto com endereço, convênio, percentual e dia de fechamento. Desconto aplicado no abastecimento. Fechamento mensal automático pendente.");
fleet("S-84 S-85","pneus","Posição exclusiva por veículo e série em uso. Instalação e remoção com medição, desgaste e distância.");
fleet("S-88 S-89","seguros","Apólice por veículo, vigência, coberturas, prêmio, franquia, assistência e contatos. Associação com sinistros.");
fleet("S-90 S-91","sinistros","Dados do acidente, terceiros, boletim, protocolo, danos, franquia e indenização. Apólice opcional validada por veículo e data.");
fleet("S-92 S-93","consumo-frota","Consumo entre tanques completos com abastecimentos parciais. Histórico de médias abaixo da meta, filtros e CSV. Os demais alertas estão em Vencimentos e revisões.");
const driving = (ids,key,scope) => review("logistica","drivvo",ids,key,scope);
driving("S-24","locais-frota","Nome, endereço, observações e situação. Seleção de origem e destino em modelos de rota e viagens, sem geocodificação.");
driving("S-28","motivos-frota","Motivos ativos para viagens e rotas, com nome, situação e observações.");
driving("S-01 S-02 S-05 S-06 S-07 S-08 S-14 S-15 S-16 S-17","historico-frota","Seletor do veículo, período, tipo, busca, acesso aos registros e CSV. Gráficos e painéis específicos por tipo pendentes.");
driving("S-03 S-09","frota","Veículo, marca, modelo, combustível, odômetro, custos e atalho para o histórico.");
driving("S-11","consumo-frota","Cálculo em km/L, filtro de período e veículo, ciclos completos e alertas abaixo da meta.");
driving("S-12 S-13","resultado-frota","Filtro por receita ou despesa, datas e veículo, com totais. Valores de operação adicionais entram após confirmação.");
driving("S-18","vencimentos-frota","Lembretes ativos, documentos e revisões, filtro de tipo, veículo, intervalo, alertas e CSV.");
driving("S-22","combustiveis","Cadastro de combustível usado no abastecimento. Volumes em litros.");
driving("S-23","postos","Cadastro de postos com endereço, convênio e desconto.");
driving("S-25 S-26 S-27","categorias-frota","Cadastro comum de categorias com uso em manutenção, receita ou despesa. A validação impede o uso em operações incompatíveis.");
driving("S-29","abastecimentos","Data, hora, odômetro, litros, valor por litro, descontos e total calculado, motorista, pagamento, motivo e anexo.");
driving("S-30 S-31","caixa-frota","Receitas e despesas por categoria, motorista, KM, desconto, forma de pagamento e anexo. Número de parcelas informativo.");
driving("S-32","manutencoes","Serviço no veículo, tipo, data e hora, odômetro, custo, revisão, anexo e observação. Sem parcelamento ou composição por item.");
driving("S-33","viagens","KM inicial e final, tarifa, distância e receita apurados ao registrar o retorno.");
driving("S-34","leituras","Leitura com anexo, observação e confirmação sem retrocesso do odômetro ou da data.");
driving("S-35","checklists","Registro avulso ou vinculado a uma viagem, com resultado, data, odômetro e anexo.");
driving("S-36","lembretes-frota","Lembrete por veículo com data, limite de KM opcional e conclusão. Associação automática ao tipo de despesa pendente.");

const hostRoom = "/videoconferencia/sala/{id}";
shared("/conhecer#sala", "Prévia local com seleção de sala, perfil, nome e identificador, exemplo aleatório e limpeza. A prévia não conecta à reunião. As credenciais da API ficam no servidor.", [
    ["videoconferencia","plugnmeet","P-01"],
]);
const live=(source,ids,anchor,scope)=>review("videoconferencia",source,ids,"reunioes",scope,hostRoom+"#"+anchor);
live("mirotalk-sfu","S-03","people","Pesquisa, papéis, admissão, recusa, remoção e mão levantada. A lista mostra convites e situação de admissão. Presença em tempo real por dispositivo pendente.");
live("mirotalk-sfu","S-04","settings","Microfone, câmera, saída, qualidade, espelhamento, redução de ruído, destaque do orador, aviso de mão levantada e bloqueios. Sem transmissão, telefonia, gravação ou avatar.");
live("plugnmeet","S-02","people","Busca e sorteio entre convidados admitidos na sala atual. A lista de convidados não mede presença online.");
live("plugnmeet","S-04","reactions","Sete reações temporárias por participante, mão levantada e controle pela organização.");
live("plugnmeet","S-05","board","Desenho livre compartilhado com cor, espessura, desfazer por autor, limpeza, bloqueio e exportação PNG. Sem importação de apresentações.");
live("plugnmeet","S-06","share","Enquete, link HTTPS, apresentação de vídeo, bloco de notas, cronômetro, moderação e grupos. Transmissão ao vivo, IA, transcrição e tradução pendentes.");
live("plugnmeet","S-07","settings","Bloqueios de entrada, áudio, câmera, compartilhamento de tela, notas, quadro e reações para o conjunto de convidados. Chat com pausa própria.");
live("plugnmeet","S-08","people","Busca, mensagem de espera, admissão ou recusa individual. A página de espera é atualizada pelo convidado.");
live("plugnmeet","S-09","groups","Duas a oito salas, alocação aleatória ou manual, escolha e retorno opcionais, duração, boas-vindas e cópias independentes de notas, quadro e enquete. Mídia e chat por grupo.");
live("plugnmeet","S-10","share","URL HTTPS direta ou envio MP4/WebM até 8 MB. Carregamento mediante ação local, reprodução coordenada, pausa e retirada. Sem integração com plataformas de streaming.");
for (const [source,id] of [["kmeet","S-08"],["mirotalk-sfu","S-02"],["plugnmeet","S-03"]])
    live(source,id,"chat","Chat coletivo da sala atual, busca, ampliação e moderação de texto. Anexos e conversas privadas pendentes.");
review("videoconferencia","kmeet","P-02 P-04 S-03 S-04 S-05","preferencias","Preferências por navegador e prévia local com encerramento da captura. Saída depende da compatibilidade do dispositivo.");
review("videoconferencia","kmeet","P-06 S-01 S-02 S-06","participar","Código ou link individual deste ambiente. Nome e papel definidos pelo convite, com senha e admissão quando exigidas.");
review("videoconferencia","plugnmeet","S-01","participar","Prévia de câmera e microfone com permissão local. Entrada silenciosa e papel definidos pelo convite.");
review("videoconferencia","plugnmeet","P-02","reunioes","Identificação da reunião e do convidado. Credenciais LiveKit configuradas no servidor. A tela de configuração da demonstração do fornecedor fica fora do escopo.");
const escape = text => String(text ?? "").replaceAll("|", "\\|").replaceAll(/\r?\n/g, " ");
const sections = ["# Inventário das referências dos sete módulos", "",
    "O vínculo indica a rotina do Core correspondente ou candidata a partir do Mapa de telas. Os campos e as ações originais permanecem nas fichas vinculadas. A presença do vínculo indica rastreabilidade e requer verificação do comportamento em homologação.",
    "", "As observações delimitam o que foi comparado em cada referência revisada. Uma rota candidata pode cobrir apenas parte da tela. Uma referência sem rota continua em revisão ou depende de implementação.",
    "", "[Estado dos fluxos e critérios da virada](expansao.md)", ""];
const counts = [];
const anchors = new Map();

async function verifyAnchor(file, anchor) {
    if (!anchors.has(file)) {
        const doc = await readFile(new URL("../../" + file, output), "utf8");
        const ids = new Set();
        for (const [, id] of doc.matchAll(/<a\s+(?:id|name)=["']([^"']+)["']/gi)) {
            if (ids.has(id)) throw new Error("Âncora repetida em " + file + "#" + id);
            ids.add(id);
        }
        anchors.set(file, ids);
    }
    if (!anchor || !anchors.get(file).has(anchor)) throw new Error("Destino ausente em " + file + "#" + anchor);
}

for (const slug of expansionProducts) {
    const module = catalog.find(item => item.slug === slug);
    const context = createContext({ window: {}, document: { documentElement: { dataset: { produto: slug } } }, URLSearchParams });
    const load = async file => runInContext(await readFile(new URL(file, sources), "utf8"), context, { filename: file, timeout: 5000 });
    for (const file of ["produtos.js", "dominios.js"]) await load(file);
    if (slug === "oticas") for (const file of ["configuracao", "cadastros"]) await load("oticas/" + file + ".js");
    for (const file of ["dados-exemplo.js", "dados.js", "crud.js", "interface.js"]) await load(file);
    if (slug === "oticas")
        for (const file of ["operacao", "arquivos", "fluxos", "telas", "cobertura"]) await load("oticas/" + file + ".js");
    let matrix;
    context.window.TonniUI.download = (_, body) => { matrix = JSON.parse(body); };
    await load("inventarios/" + slug + ".js");
    await load("inventario.js");
    context.window.TonniInventarioUI.exportMatrix();
    const rows = [];
    let linked = 0;
    let reviewed = 0;
    for (const source of matrix.fontes) for (const entry of source.telas) {
        const file = entry.arquivo || source.fonte;
        await verifyAnchor(file, entry.ancora);
        const ref = [slug, file.split("/").at(-2), entry.id].join("/");
        const match = reviews.get(ref);
        const key = match ? match.key : entry.rotinaRelacionada;
        const resource = module.resources.find(candidate => candidate.key === key);
        if (match) {
            if (key && !resource) throw new Error("Rotina ausente para " + ref);
            reviewed++;
            reviews.delete(ref);
        }
        const path = match?.route ?? (resource ? (slug === "editais" ? publicTenderRoutes[resource.key] : null)
            ?? `/${slug}/gestao/${resource.key}` : null);
        if (path) linked++;
        const url = "../../" + file + "#" + entry.ancora;
        const target = path ? "`" + path + "`" : match ? "Pendente" : "Equivalência a revisar";
        const annotation = match ? " · " + escape(match.scope) : "";
        rows.push(`| ${escape(source.nome)} | [${escape(entry.id + " " + entry.titulo)}](<${url}>) | ${entry.campos.length} | ${entry.acoes.length} | ${target}${annotation} |`);
    }
    counts.push([slug, rows.length, module.resources.length, linked, reviewed]);
    sections.push("## " + slug, "", `${rows.length} referências · ${linked} com rota candidata · ${rows.length - linked} sem rota · ${reviewed} com observações de escopo`, "",
        "| Sistema de origem | Referência | Campos | Ações | Rota candidata e escopo |", "|---|---|---:|---:|---|", ...rows, "");
}
if (reviews.size) throw new Error("Referências de origem ausentes " + [...reviews.keys()].join(", "));
const result = sections.join("\n") + "\n";
if (process.argv.includes("--check")) {
    if ((await readFile(output, "utf8")).replaceAll("\r\n", "\n") !== result) throw new Error("Atualize o inventário da expansão.");
} else await writeFile(output, result);
for (const [slug, states, pages, linked, reviewed] of counts)
    console.log(`${slug} · ${states} referências · ${pages} descrições de rotina · ${states - linked} sem rota · ${reviewed} com observações`);
