# Plano de desenvolvimento do Tonni para oito segmentos

> **Arquitetura revisada.** Adote o [plano de implementação dos segmentos independentes](<Plano de implementação dos segmentos independentes.md>) para login, empresas, matriz e filiais, permissões, dados e relatórios. O escopo funcional por segmento abaixo serve como referência dos fluxos operacionais.

## Escopo da primeira versão

A primeira versão entrega oito módulos web no mesmo domínio. Uma empresa usa uma única conta para os segmentos contratados e suas filiais. O funcionário usa um único login e acessa apenas as combinações de segmento, filial e ações autorizadas. A entrega começa por login, permissões, cadastros e relatórios. A versão é liberada com os oito fluxos operacionais completos, os relatórios correspondentes e as integrações essenciais homologadas no escopo de cada piloto.

Na pasta `Tonni Core`, o material reaproveitável é o [inventário das 24 análises](Analises/README.md), as capturas e a planilha de pesquisa. A pasta examinada ainda está na fase de especificação. A inspeção não localizou repositório Git, código de aplicação, banco, migrações nem configuração de hospedagem nessa pasta. O plano parte de uma nova base técnica e usa as análises como requisitos e referência para os testes de aceitação.

As 562 telas e estados internos observados em 13 sistemas dão evidências de navegação, campos, dependências e restrições. Cada requisito de paridade deve indicar seu segmento, fonte, evidência e teste de aceitação. Uma operação verificada com registro de teste tem evidência mais forte que um formulário aberto. Funções anunciadas em material público ou exibidas atrás de um plano entram no escopo do segmento com uma etapa de validação funcional. Um menu “em breve” registra uma sinalização, e sua inclusão depende de confirmar a disponibilidade por outra evidência do mesmo segmento. A operação real do cliente e os requisitos aplicáveis devem ser confirmados nos pilotos quando o benchmark mostra só parte da regra. [Índice e pendências por fornecedor](Analises/README.md).

## Arquitetura e tecnologia

Proposta de arquitetura orientada à API, com **backend modular**, banco PostgreSQL e uma aplicação web que abre a identidade do módulo pela URL. O backend começa como uma aplicação única para simplificar a operação, com interfaces e migrações de banco por módulo. Cada módulo controla suas rotas, regras, telas específicas, tabelas e permissões. Serviços de identidade, arquivos, relatórios, documentos e auditoria têm contratos comuns. Uma mudança de módulo deve passar por teste de contrato e de regressão de isolamento antes da publicação.

| Camada | Tecnologia proposta | Aplicação no Tonni |
|---|---|---|
| Web | React e TypeScript | Componentes de formulário, lista, busca, filtros, relatórios e navegação comuns. Cada módulo carrega seu tema, menu, vocabulário, rotas e formulários. |
| Webservice | ASP.NET Core sobre .NET 10 LTS, HTTP/JSON e OpenAPI | API versionada em `/api/v1`, contratos tipados, paginação, erros padronizados e clientes gerados para web e aplicativos. |
| Dados | PostgreSQL 18 e EF Core | Banco relacional com schemas por domínio, migrações testadas, integridade referencial e políticas por linha nas tabelas de escopo operacional. |
| Identidade | Provedor OpenID Connect, com Keycloak como opção inicial | Uma identidade por pessoa, MFA, convites, recuperação e sessões. O Tonni mantém a autorização por empresa, segmento, filial e ação. |
| Processamento e arquivos | Worker .NET, fila transacional no PostgreSQL e armazenamento privado compatível com S3 | Geração de PDF, notificações, relatórios, fotos, assinaturas e integrações com retentativas, deduplicação e registro de falhas. |
| Operação | Containers, ambientes separados, CI/CD e telemetria com OpenTelemetry | Migrações automatizadas, cópias de segurança com teste de restauração, métricas de erros e filas e rastreamento de chamadas. |

A política de suporte LTS sustenta a escolha do .NET 10. O PostgreSQL permite reforçar o isolamento com segurança por linha. O OpenID Connect permite reaproveitar a identidade em diferentes clientes. [Suporte oficial do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Segurança por linha no PostgreSQL 18](https://www.postgresql.org/docs/18/ddl-rowsecurity.html) · [OpenID Connect no Keycloak](https://www.keycloak.org/securing-apps/oidc-layers).

### Endereços e identidade dos módulos

| Segmento | URL proposta | Identificador da API e do domínio |
|---|---|---|
| Manutenção, inspeção e recarga de extintores | `tonni.com.br/extintores` | `extintores` |
| Medicina e segurança do trabalho | `tonni.com.br/sst` | `sst` |
| Climatização | `tonni.com.br/climatizacao` | `climatizacao` |
| Segurança eletrônica | `tonni.com.br/seguranca` | `seguranca` |
| Dedetização | `tonni.com.br/dedetizacao` | `dedetizacao` |
| Distribuição de água e gás | `tonni.com.br/agua-e-gas` | `agua-gas` |
| Energia solar | `tonni.com.br/energia-solar` | `solar` |
| Locação de equipamentos | `tonni.com.br/locacao` | `locacao` |

O cabeçalho conserva a marca **Tonni** e mostra segmento e filial atuais. Nome comercial do segmento, logotipo, cores, menu, termos, textos e documentos vêm da configuração do módulo. O mesmo componente de cadastro pode exibir “Local de instalação” em Segurança e “Local atendido” em Dedetização. A mesma regra cobre listagens, relatórios, PDFs e telas vazias. A entrada direta por URL valida a sessão e o contexto. A troca de segmento ou filial atualiza a navegação, limpa os dados e filtros do contexto anterior e carrega as permissões do novo contexto.

### Divisão entre plataforma e segmentos

| Recurso comum | Reutilização e fronteira |
|---|---|
| Empresas, filiais e perfis | A matriz cadastra filiais, administra segmentos contratados e atribui permissões. Cada módulo declara suas próprias ações, como `locacao.confirmar_devolucao` e `extintores.vincular_selo`. |
| Cadastro e busca | Identificação básica do cliente comum à empresa. Cada módulo fornece seus campos, cadastros técnicos, contatos, endereços, referências e regras de validação. |
| Ordens, tarefas e documentos | Reutilizar formulários, agenda, anexos, fotos, assinatura, histórico, PDF e execução de transições. Cada domínio decide se usa O.S., projeto, visita, pedido ou contrato e controla seus campos, pré-requisitos e estados. |
| Regras configuráveis | O administrador da matriz monta campos obrigatórios, etapas, aprovações e modelos de documentos **por empresa e segmento**. A interface oferece prévia, teste, publicação, histórico e versão. Operações abertas e documentos emitidos preservam a versão aplicada. Cada segmento valida suas regras operacionais obrigatórias. |
| Orçamento, estoque e financeiro | Reutilizar mecanismo de itens, movimentos, totais e documentos quando as análises do próprio segmento justificarem o recurso. Estoque, caixa, contratos, orçamento e integrações são habilitados por segmento, com saldos e lançamentos no escopo de origem. |
| Relatórios, notificações e auditoria | Componentes comuns para filtros, exportação, entrega de notificações e trilha. Conteúdo, destinatários, indicadores detalhados e modelos específicos são definidos por módulo e respeitam seu escopo. |

### Banco de dados e isolamento

- **Conta e contexto.** `empresa`, `filial`, `segmento`, `empresa_segmento`, `usuario`, `vinculo`, `papel` e `permissao`. Um vínculo avalia empresa, segmento e filial juntos. A sessão identifica a pessoa e a API verifica o direito efetivo antes de cada operação.
- **Ficha única.** `cliente` mantém um identificador estável e os dados de identificação aprovados, por exemplo nome ou razão social e documento quando usado. A deduplicação normaliza o identificador dentro da empresa e resolve homônimos sem documento por revisão. Vincular a ficha a outro contexto é operação autorizada e auditada. Alterações gerais de identificação têm efeito na ficha única e ficam no histórico.
- **Contatos, endereços e operação.** `cliente_contexto` liga a ficha à combinação empresa, segmento e filial. Cada contexto possui seus próprios contatos, endereços e dados específicos. Ordens, projetos, pedidos, anexos, tabelas de preço, estoque e movimentos financeiros conservam o contexto de origem. Chaves compostas validam os vínculos, inclusive quando um registro aponta para outro. Documentos e transações guardam o retrato dos dados usados na emissão.
- **Schemas.** `core` guarda identidade de negócio e metadados compartilhados. Os oito módulos possuem schemas de domínio próprios. `sst_clinico` tem acessos e funções de banco separados. `auditoria` e `relatorios` guardam eventos e projeções com escopo. Relações entre módulos passam por contratos explícitos. Cada módulo é responsável por suas migrações.
- **Defesa em profundidade.** A API limita a leitura, a escrita, a exportação e os downloads ao contexto autorizado. O banco revalida o escopo em tabelas protegidas por políticas por linha, com papéis de execução sem privilégios de proprietário ou bypass, contexto transacional e testes de reutilização de conexão. Processos agendados e integrações usam identidades limitadas ao mesmo escopo. [Políticas por linha e exceções de privilégios no PostgreSQL](https://www.postgresql.org/docs/18/ddl-rowsecurity.html).
- **Concorrência e integridade.** Operações de reserva, baixa, entrega, devolução e emissão usam transações, restrições de integridade e chaves de idempotência. Integrações registram a intenção na mesma transação da ação de negócio e enviam a mensagem após a confirmação. Migrações preservam registros anteriores e são ensaiadas em homologação.

### Autenticação, autorização e auditoria

- **Administrador da matriz.** Gerencia segmentos contratados, filiais, usuários, permissões, regras por segmento e relatórios administrativos. O acesso a prontuários exige autorização clínica específica, inclusive para quem administra a matriz.
- **Técnico.** Tem permissões iniciais de cadastro e relatório no escopo concedido e atualiza somente as ordens atribuídas a ele. A matriz ajusta permissões por recurso e ação, inclusive visualização, criação, edição, aprovação e exportação. A regra de atribuição da ordem é verificada no servidor.
- **Profissional autorizado.** Acessa prontuários e atendimento clínico conforme autorização própria, revisável e revogável. Concessões clínicas exigem validação do responsável designado. Relatórios administrativos recebem somente agregados ou informações operacionais necessárias e autorizadas.
- **Sessão e conteúdo.** A web usa sessão segura no servidor, cookies protegidos e defesa contra CSRF. Clientes móveis usam OIDC com Authorization Code e PKCE. Exigir MFA para acessos privilegiados ou clínicos, proteger segredos em cofre, manter arquivos privados e validar autorização a cada abertura ou emissão de um link temporário.
- **Auditoria.** Registrar consultas, alterações e exportações de prontuários, documentos protegidos e dados financeiros. Registrar também alterações de permissões e operações críticas. Cada evento identifica ator, ação, registro, contexto, data, resultado e correlação da requisição. O log guarda referências e metadados autorizados, com leitura restrita.
- **Privacidade.** Definir a finalidade, o prazo de retenção e as regras de descarte para cada classe de dados. Prever atendimento a pedidos de titulares, revisão das permissões, resposta a incidentes e validação da base legal antes de colocar fluxos clínicos em produção. [Texto compilado da LGPD](https://planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709compilado.htm).

### Relatórios

O relatório detalhado executa no segmento e na filial responsáveis. A matriz tem um painel consolidado com filtros por **segmento, filial e período**, limitado à sua empresa e aos módulos autorizados. Os totais devem ser rastreáveis ao registro de origem autorizado.

| Indicador consolidado | Definição inicial a homologar com os pilotos |
|---|---|
| Volume de O.S. | Contar identificadores únicos de ordens abertas e ordens concluídas no período, usando as datas correspondentes. Pedidos, locações e projetos têm volume próprio nos relatórios de segmento. |
| Prazos de atendimento | Medir tempo entre abertura e início e entre abertura e conclusão. Exibir percentual dentro do prazo apenas nos casos com prazo configurado, usando o fuso da filial. |
| Faturamento | Somar valores faturados ou reconhecidos segundo a mesma regra aprovada pela matriz, descontando cancelamentos e estornos. Relacionar a origem da cobrança ao documento para contar uma vez. |
| Pendências | Contar registros operacionais abertos e destacar atrasos pela data de vencimento. Cada fluxo mapeia seus estados e tipos de pendência para as categorias do painel. |

### Contrato da API e aplicativos

Um exemplo de caminho de operação é `/api/v1/empresas/{empresaId}/filiais/{filialId}/climatizacao/ordens`. A API resolve a identidade da sessão, valida o segmento contratado, a filial e a operação e aplica o mesmo controle ao portal web e aos futuros aplicativos. A especificação OpenAPI inclui exemplos de erro, paginação, envio de arquivos, revisão de registros e compatibilidade de versões antigas.

O modo de campo deverá consultar ordens atribuídas, preencher checklists, capturar fotos, colher assinaturas e alterar status offline. A primeira versão inclui um modo web de campo instalável, nas mesmas rotas, para comprovar a sincronização nos fluxos com ordens ou tarefas atribuídas. Para os futuros aplicativos, a base proposta é React Native com TypeScript e SQLite cifrado, reaproveitando o contrato da API, as regras de sincronização e os temas. Cada aplicativo usa a marca e as telas do segmento correspondente. [React Native](https://reactnative.dev/docs/getting-started) · [SQLite e SQLCipher no Expo](https://docs.expo.dev/versions/latest/sdk/sqlite/).

1. Após autenticar com internet, baixar somente ordens atribuídas, listas mínimas, versões de checklist e dados operacionais autorizados. Identificar o cache por usuário, empresa, filial e segmento. Aplicar prazo de retenção, proteção local e limpeza na troca de conta. A área clínica tem acesso on-line próprio.
2. Manter alterações e arquivos numa fila local persistente. Identificar cada operação com UUID, revisão do servidor e dependências. A pessoa acompanha os estados pendente, sincronizado e conflito, inclusive após reiniciar o aplicativo.
3. Ao recuperar conectividade, sincronizar automaticamente com o aplicativo aberto e ao retomá-lo. Usar processamento em segundo plano onde a plataforma oferece suporte. A periodicidade em segundo plano depende do navegador ou do sistema operacional. [Background Synchronization API](https://developer.mozilla.org/en-US/docs/Web/API/Background_Synchronization_API) · [Background Tasks da Apple](https://developer.apple.com/documentation/backgroundtasks/bgprocessingtask/).
4. A API revalida atribuição, permissões, regras e versão do registro. Operações repetidas devolvem o resultado original. Respostas independentes podem ser conciliadas. Mudanças incompatíveis de status ou checklist vão para resolução explícita. Revogação invalida a sincronização e limpa o cache protegido na próxima comunicação.
5. Enviar fotos e assinaturas com retomada e verificação de integridade. Confirmar no servidor a conclusão somente após a persistência das evidências obrigatórias. Preservar vinculação à ordem, autoria e timestamps de captura e recebimento.

## Escopo funcional por segmento

### 1. Manutenção, inspeção e recarga de extintores

**Fluxo de ponta a ponta.** Cadastrar cliente e local → receber extintores na coleta ou oficina → identificar cilindro e agrupar lote → inspecionar → orçar e aprovar → executar manutenção ou recarga → registrar peças, selo e certificado → expedir e entregar → cobrar e programar próximo vencimento.

- **Cadastro e rastreabilidade.** Extintor por cliente e local com número de série ou chassi, agente e capacidade, ficha técnica, situação e histórico. Busca por identificador, cliente e vencimento. QR para consulta da ficha autorizada e rastreio de selos.
- **Oficina e logística.** Recebimento individual ou por lote, checklist de inspeção, quadro de ordens por etapa, agenda de recargas e coleta, expedição, entrega e evidências. O selo é vinculado ao equipamento e ao serviço. O certificado ou laudo usa os dados da inspeção, do trabalho registrado e do responsável.
- **Materiais e gestão.** Estoque de peças, consumíveis e selos com movimentação, fornecedores, compras e inventário. Orçamentos, vendas de balcão, caixa, contas a pagar e receber, cobrança, fechamento e acompanhamento fiscal. Relatórios de vencimentos, recargas programadas, serviços, estoque, selos e resultado.
- **Equivalência complementar.** Roteirização de coletas e entregas, relatórios de ativos e consultas assistidas sobre vencimentos, orçamentos ou cobranças ficam neste módulo. Validar o assistente e o tratamento das etapas de oficina com o fornecedor e com uma oficina piloto.
- **Aceitação.** Uma ordem com dois extintores preserva a distinção entre inspeções, selos e certificados. A entrega aparece no histórico de ambos, gera a cobrança uma vez e calcula a próxima revisão conforme a regra aprovada. [Fragasoft Extintores](Analises/extintores/fragasoft/analise.md#f-02-quadro-de-ordens) · [TriGestor](Analises/extintores/trigestor/analise.md) · [Zenix](Analises/extintores/zenix/analise.md).

### 2. Medicina e segurança do trabalho

**Fluxo de ponta a ponta.** Cadastrar empregador, unidade, setor, função e trabalhador → registrar exposição, risco e inspeção → atribuir ação e controlar prazo → agendar exames e atendimento autorizado → emitir ASO e documentos pertinentes → preparar e transmitir o evento de SST aplicável → acompanhar retorno, pendências e histórico.

- **Organização.** Empregadores atendidos, estabelecimentos, setores, funções, trabalhadores, profissionais, terceiros, importação de funcionários, agenda, vencimentos, contratos e projetos de SST.
- **Prevenção.** Ambientes e GHE, perigos, matriz e inventário de riscos, PGR, inspeção por checklist, visual e fotográfica, desvios, responsáveis, evidências e planos de ação. EPI com entrega e ficha, treinamentos com solicitações e registros, CIPA, investigação de acidentes, permissão de trabalho e atividades críticas.
- **Saúde ocupacional.** PCMSO, convocação, agenda e controle dos exames, audiometria, atendimento clínico, prontuário, ASO, atestados, absenteísmo e relatório do PCMSO. Manter dados clínicos em área autorizada. Vencimentos e renovação conservam o histórico do documento.
- **Documentos e obrigações.** Arquivo digital e modelos de documentos de SST, LTCAT, laudos de insalubridade e periculosidade, PPP, avaliações de ergonomia e psicossociais com acesso adequado. Eventuais recursos de canal de denúncias e consulta assistida respeitam permissões próprias. eSocial com S-2210, S-2220 e S-2240, validação, aprovação, protocolo, rejeição e correção.
- **Aceitação.** Uma inspeção com desvio gera ação atribuída com prazo e evidência. Um profissional autorizado prepara ASO e o evento correspondente, com retorno registrado em homologação. A consulta clínica do administrador sem autorização específica é bloqueada e registrada. [OnSafety](Analises/medicina-e-seguranca-do-trabalho/onsafety/analise.md#or-47-cadastro-de-aso) · [Bevart](Analises/medicina-e-seguranca-do-trabalho/bevart/analise.md) · [Emitaaso](Analises/medicina-e-seguranca-do-trabalho/emitaaso/analise.md).

### 3. Climatização

**Fluxo de ponta a ponta.** Cadastrar cliente → local → ambiente → equipamento → orçamento ou contrato de manutenção → configurar rotina e calendário do PMOC → gerar e executar O.S. → entregar relatório e evidências → atualizar histórico, vencimentos e cobrança.

- **Ativos e atendimento.** Locais, ambientes, modelos, fabricantes, capacidade, refrigerante, dados técnicos, QR e histórico de cada equipamento. Agenda, visitas, preventiva, corretiva, suporte de campo, serviços, peças, procedimentos, fotos, assinatura, relatório de visita e garantia.
- **PMOC.** Planos e rotinas por equipamento, ambiente, periodicidade e responsável. A manutenção programada gera atividade ou O.S. conforme a regra. Registrar revisão, aprovações, histórico, comprovantes de execução, renovação, conformidade e documento de PMOC com acesso do cliente autorizado.
- **Comercial e gestão.** Oportunidades, orçamento, conversão em O.S., contratos e recorrências. Estoque de peças, custos de mão de obra e deslocamento, contas, mensalidades, comissões e fiscal de serviço conforme configuração. Relatórios de carteira de O.S., conformidade, ativos, orçamentos e clientes sem atendimento.
- **Recursos específicos.** Calculadoras técnicas, cadastro assistido, portal do cliente e monitoramento de temperatura com faixa, sensor, alarme e abertura opcional de O.S. A V1 inclui o fluxo de alarmes com fonte de teste e adaptador para a instalação do piloto. Modelos, conexão Sitrad e hardware compatível devem ser homologados com o ambiente do cliente.
- **Aceitação.** Um equipamento cadastrado em um ambiente entra na rotina correta, gera a ordem esperada e recebe o resultado de campo no histórico e no PMOC. Um alarme repetido para a mesma ocorrência gera uma única ordem quando a automação está habilitada. [Friolab](Analises/climatizacao/friolab/analise.md#fr-14-pmoc) · [Gestione Facil](Analises/climatizacao/gestione-facil/analise.md) · [Ordemio](Analises/climatizacao/ordemio/analise.md).

### 4. Segurança eletrônica

**Fluxo de ponta a ponta.** Cadastrar cliente e unidade monitorada → cadastrar sistema e equipamentos → abrir chamado ou ocorrência → classificar e atribuir → agendar instalação ou manutenção → executar checklist → registrar evidências, conclusão e relatório → atualizar o histórico da unidade e do equipamento.

- **Cadastro técnico.** Unidades, centrais, câmeras e pontos, alarme, cerca elétrica, controle de acesso, interfonia e portões. Campos de série, comunicação, capacidade, armazenamento, retenção informada e garantia conforme o equipamento. Registro de configuração técnica com acesso controlado.
- **Operação.** Tipos de O.S. corretiva, preventiva, preditiva e garantia, planos de manutenção, agenda, serviços, equipamentos e item avulso. Checklists específicos por sistema, fotos, assinatura e relatório de visita. Implantar atendimento de ocorrências com histórico e vinculação a unidade, chamado e ordem.
- **Comercial e gestão.** Cliente e contrato por unidade, orçamento, manutenção recorrente, estoque de peças quando utilizado, recebíveis, dashboards de atendimentos e relatórios por tipo, unidade, técnico e prazo.
- **Integrações e aceite.** A V1 registra ocorrências, encaminhamento e resolução no Tonni. Recebimento automático de centrais exige confirmar os protocolos e equipamentos do piloto. Uma ocorrência de alarme é vinculada a uma unidade e gera uma O.S. compatível com o checklist da central. O relatório mantém histórico e evidências. [Atende O.S.](Analises/seguranca-eletronica/atende-os/analise.md#at-12-equipamentos) · [Docniza](Analises/seguranca-eletronica/docniza/analise.md) · [Hesed Seg](Analises/seguranca-eletronica/hesed-seg/analise.md).

### 5. Dedetização

**Fluxo de ponta a ponta.** Registrar oportunidade e local atendido → orçar e aprovar contrato → criar visita ou série e programar rota → executar O.S. → registrar aplicação, materiais, pontos e evidências → emitir certificado ou laudo → cobrar e agendar retorno.

- **Comercial e operação.** Contatos locais de atendimento, funil e origens, orçamentos, contratos, recorrência, agenda, visitas, rotas, atribuição de equipe, checklists, evidências e histórico.
- **Controle de pragas.** Cadastro de pragas, áreas, pontos de monitoramento e Manejo Integrado de Pragas (MIP). Registro de inspeção, ocorrência, intervenção, revisita e evolução por local. Cadastro e movimentação de produtos, lotes, validade e depósitos. Equipamentos, EPI e veículos para a operação da equipe.
- **Documentos e financeiro.** Certificado de serviço, laudo e contrato a partir da O.S. e de versões aprovadas. Registrar responsáveis, ocorrências e retornos. Recebíveis, pagamentos, fornecedores, reembolsos, comissões, inadimplência, custos de produtos e relatórios por cliente, serviço, origem e receita.
- **Aceitação.** Um contrato recorrente abre a visita prevista. A execução consome o lote registrado uma vez, consolida evidências da visita, gera o certificado rastreável e programa o retorno sem misturar dados de outro segmento ou filial. [DedetizaGestor](Analises/dedetizacao/dedetizagestor/analise.md#dg-11-mip) · [SysField](Analises/dedetizacao/sysfield/analise.md) · [Gestão Dedetizadora](Analises/dedetizacao/gestao-dedetizadora/analise.md).

### 6. Distribuição de água e gás

**Fluxo de ponta a ponta.** Configurar produtos, estoque, preços e taxas → registrar pedido com endereço e condição de pagamento → separar itens → montar rota e despachar → confirmar entrega e troca → movimentar vasilhames e estoque → receber ou abrir saldo a prazo → conciliar rota e caixa.

- **Pedidos e catálogo.** Água, gás e acessórios conforme o catálogo, volumes e embalagens, preço conforme troca ou venda avulsa, área e taxa de entrega, forma de pagamento, venda a prazo, balcão e link de pedido. Contatos e endereços ficam na filial e no segmento.
- **Logística.** Agrupar pedidos por rota, ordenar paradas, atribuir entregador, acompanhar estados, tratar entrega parcial ou frustrada e registrar confirmação. A calculadora de quilometragem, diesel, custo e margem usa cenário próprio. A confirmação da entrega movimenta os registros operacionais.
- **Vasilhames e gestão.** Controlar cheios, vazios, troca, casco pendente e comodato com ficha, cliente, histórico e retorno. Contratos de fornecimento, estoques, compras e fornecedores, despesas, caixa, recebíveis, fechamento por rota e fiscal aplicável a cada operação.
- **Aceitação.** Um pedido de galão com troca e taxa definida calcula o total, registra apenas os itens realmente entregues, movimenta o casco, abre o saldo a prazo, quando selecionado, e entra uma vez no fechamento. O ajuste fictício do preço do diesel recalcula custo e lucro da rota mantendo a receita do cenário. [GÁS GLP](Analises/distribuicao-de-agua-e-gas/gas-glp/analise.md#gl-26-simulacao-da-rota-com-custo-de-diesel-alterado) · [Sistema Revenda Gás](Analises/distribuicao-de-agua-e-gas/sistema-revenda-gas/analise.md) · [FazPedidoPro](Analises/distribuicao-de-agua-e-gas/fazpedidopro/analise.md).

### 7. Energia solar

**Fluxo de ponta a ponta.** Registrar lead e unidade consumidora → cadastrar consumo, tarifa, localização e objetivo → dimensionar e desenhar sistema → gerar proposta e comparar cenários → registrar aceite → abrir projeto → acompanhar instalação, documentos e homologação → entregar e consultar histórico.

- **Comercial e cadastro.** CRM de leads, clientes e locais, origem, atividades, funil, catálogo de módulos, inversores e serviços, distribuidora, consumo histórico e parâmetros comerciais. Propostas versionadas, modelos, equipamentos, custos, margem e condições de pagamento.
- **Projeto fotovoltaico.** Área de instalação, potência, orientação, inclinação, sombreamento ou premissa adotada, perdas, estimativa de geração, economia e retorno sob premissas identificadas. Guardar fonte, data, versão e entradas do cálculo. Permitir simulações e comparação com casos revisados por profissional técnico.
- **Execução e homologação.** A proposta aceita se converte em projeto com a revisão aprovada. Acompanhar tarefas, responsáveis, documentos técnicos, instalação, entrega, protocolo e resposta da distribuidora. Na V1 o protocolo externo pode ser registrado manualmente com evidência.
- **Equivalência comercial.** Relatórios comerciais, radar, modelos, marketing e site comercial foram sinalizados atrás de restrição de plano. Validar o comportamento de cada recurso antes de fechar seus critérios de aceitação. Compras, frota, logística e demais itens marcados “em breve” ficam sujeitos à comprovação de oferta no segmento. [Radar no Orçamento Solar](Analises/energia-solar/orcamento-solar/analise.md#s-03-radar-upgrade) · [Marketing no Orçamento Solar](Analises/energia-solar/orcamento-solar/analise.md#s-17-marketing-upgrade).
- **Aceitação.** O mesmo cenário reproduz o cálculo com parâmetros versionados. A proposta aceita congela os dados técnicos e comerciais usados no projeto. O projeto avança até entrega e histórico de homologação. CRM e propostas foram vistos com restrição de plano em Orçamento Solar. Projeto e homologação são funções de oferta cuja operação precisa de validação antes de fechar a especificação. [Orçamento Solar](Analises/energia-solar/orcamento-solar/analise.md#s-42-propostas) · [OpenSolar](Analises/energia-solar/opensolar/analise.md) · [AxyalSun](Analises/energia-solar/axyalsun/analise.md).

### 8. Locação de equipamentos

**Fluxo de ponta a ponta.** Cadastrar item e período disponível → orçar → aprovar e reservar → emitir contrato → retirar ou agendar entrega → registrar prorrogação, devolução parcial ou total → vistoriar e liberar item ou encaminhar para manutenção → cobrar e conciliar recebimento.

- **Acervo e disponibilidade.** Equipamentos por categoria, unidade ou quantidade, identificação, fotos, condição, estoque e histórico. Preços por diária, semana, quinzena ou mês, frete, período, obra ou local. A disponibilidade considera reservas simultâneas, unidades alugadas e manutenção.
- **Contrato e operação.** Orçamento convertido em locação, contrato e recibos, retirada, despacho, entrega, devolução parcial, antecipação, prorrogação, cancelamento, avaria, atraso e vistoria. Encaminhar o equipamento avariado para manutenção e tornar disponível apenas quando o estado permitir.
- **Financeiro e gestão.** Parcelamento e recebimento parcial, descontos, ajuste de vencimento, estorno, contas a pagar e receber, compras, fornecedores, despesas, fechamento e lembretes. Registrar a necessidade de nota fiscal na locação e vincular o documento quando aplicável. Relatórios de utilização, disponibilidade, histórico por item, inadimplência, receita e resultado.
- **Catálogo público de locação.** Publicar catálogo e página própria por empresa, com seleção dos itens que podem aparecer, identidade visual, canais de contato e pedido de orçamento. O conteúdo do catálogo usa uma projeção separada da ficha interna. [Meu site no LocaFacil](Analises/locacao-de-equipamentos/locafacil/analise.md#s-15-meu-site).
- **Aceitação.** Duas reservas concorrentes para a última unidade produzem uma confirmação. Numa devolução parcial, somente as unidades recebidas e liberadas voltam à disponibilidade. O contrato conserva itens restantes e o financeiro aplica os ajustes autorizados. [LocAki](Analises/locacao-de-equipamentos/locaki/analise.md#l-14-nova-locacao) · [LocaFacil](Analises/locacao-de-equipamentos/locafacil/analise.md) · [Sisloca](Analises/locacao-de-equipamentos/sisloca/analise.md).

## Integrações e dependências de lançamento

| Integração | Decisão para a primeira versão |
|---|---|
| Identidade e e-mail transacional | **Indispensáveis na plataforma.** Provedor de identidade e e-mail para convite, validação de conta, recuperação, avisos e links autorizados. Histórico do envio e retentativa. |
| Armazenamento privado e documentos | **Indispensáveis na plataforma.** Serviço de arquivos e geração de PDF versionado para evidências, relatórios, termos, certificados e contratos. Usar assinatura eletrônica com trilha onde o documento admitir o método. Certificado ou assinatura específica fica condicionada aos documentos e emissores homologados. |
| eSocial | **Indispensável em SST.** Implementar preparo, validação por leiaute, aprovação, envio e leitura de retorno para S-2210, S-2220 e S-2240. Entrega passa por produção restrita. Produção depende do credenciamento, certificado ou representação, conforme o ambiente aplicável e o responsável. Registrar protocolo e retificar no mesmo histórico. [Documentação técnica do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/documentacao-tecnica) · [Manual Web Geral do eSocial](https://www.gov.br/esocial/pt-br/empresas/manual-web-geral/manual-web-geral/). |
| Fiscal | **Indispensável onde a operação do piloto inclui emissão no Tonni.** Planejar adaptadores para NFS-e em Extintores e Climatização quando aplicável, e documentos fiscais de mercadorias em Extintores e Água e Gás conforme os cenários observados. Confirmar tipo de documento, emissor, credencial, ambiente e cobertura por empresa e localidade. O financeiro continua capaz de vincular documento emitido externamente em cenários manuais. [Documentação de produção da NFS-e](https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/documentacao-atual) · [Manual técnico de NF-e e NFC-e](https://moc.sped.fazenda.pr.gov.br/NFe_NFCe/VisaoGeral.html). |
| Fonte de dados solares | **Indispensável em Solar.** Conectar pelo servidor uma fonte documentada de irradiância ou geração estimada. Validar o PVGIS nos locais do piloto. Permitir entrada técnica manual justificada e registrar fonte, premissas e versão do cálculo. Tarifas ficam configuráveis e datadas. [API do PVGIS](https://joint-research-centre.ec.europa.eu/photovoltaic-geographical-information-system-pvgis/using-pvgis-5/api-non-interactive-service_en). |
| Endereço, mapas e roteamento | **Indispensável para a roteirização automática de Água e Gás.** Usar o mesmo adaptador somente para os fluxos comprovados de coleta, entrega ou rota em Extintores e Dedetização. Permitir edição manual de sequência e registro de quilometragem. Homologar cobertura e qualidade dos endereços no piloto. |
| Sensores de temperatura | **Condicionada ao fluxo de monitoramento de Climatização.** Implementar ingestão, regra de alarme e abertura de ordem usando fonte de teste. Habilitar adaptador real para o equipamento ou serviço instalado no piloto que utiliza monitoramento. |
| WhatsApp, Pix automático, portais de distribuidoras e centrais de monitoramento | **Configuração por módulo.** A V1 registra contato, cobrança, recebimento, protocolo ou ocorrência nos fluxos que pedem essas funções. Automação externa entra quando o respectivo caso de uso e a credencial do piloto forem confirmados. E-mail e links autorizados cobrem convites e envio de documentos. A distribuição de água e gás tem link de pedido próprio. |

Toda integração usa credenciais por empresa ou filial quando aplicável, controle de acesso, testes com ambiente adequado, reenvio idempotente e rastreamento de status. O requisito de emissão, transmissão, credenciamento ou assinatura é verificado com o responsável da operação antes de habilitar produção.

## Sequência de desenvolvimento e critérios de entrega

| Etapa | Entrega | Critério para avançar |
|---|---|---|
| 1. Fechar requisitos e contratos | Transformar os 24 estudos em backlog por segmento. Registrar fluxo, origem, evidência, campos, dependência e caso de aceitação. Aprovar protótipo das oito rotas, vocabulário, temas, permissões e quatro métricas consolidadas. | Cada requisito pertence à plataforma ou a um segmento com evidência própria. Funções vistas apenas em oferta têm verificação atribuída no backlog. |
| 2. Construir a base web e os dados | Repositório, ambientes, API OpenAPI inicial, login, empresas, filiais, concessões de acesso, ficha única, contexto local de cliente, layout por rota, auditoria e relatórios básicos. | Uma empresa com duas filiais e dois segmentos usa login único. Segregar leitura, alteração, exportação, anexos e acesso direto por URL. |
| 3. Construir recursos reutilizáveis | Agenda, ordens e tarefas, configuração versionada por segmento, aprovação, documentos, anexos, notificações, financeiro e estoque quando necessários e primeiro teste de campo offline. | Alterar fluxo, campos ou modelo em um segmento mantém a versão dos registros anteriores e preserva os outros módulos. Reenvio de operação offline mantém um só resultado. |
| 4. Implementar os oito fluxos | Cortes funcionais por segmento com os respectivos cadastros, operação, dependências, relatórios e dados de demonstração. Organizar frentes paralelas por domínio. | Executar o fluxo de ponta a ponta e os casos de erro de cada um dos oito segmentos com papéis, filiais e dados de teste separados. |
| 5. Homologar integrações e paridade | Testar eSocial, fiscal, solar, rotas e sensores conforme o piloto. Validar casos de relatório, falhas de integração e funções anunciadas com regras de negócio abertas. | Cada integração indispensável tem caso positivo, rejeição, retentativa sem duplicação e caminho operacional durante indisponibilidade. |
| 6. Validar e lançar a primeira versão | Rodar regressão dos oito módulos, testes de isolamento e auditoria, restauração de backup e testes de campo em dispositivos representativos. | Liberar as oito rotas após aceite dos oito fluxos, dos relatórios detalhados e consolidados e do modo offline no ambiente suportado. |

### Cenários que bloqueiam a liberação

- A mesma ficha de cliente é localizada em dois segmentos autorizados. Ao editar contato ou endereço de uma filial em um segmento, a outra combinação mantém seus próprios registros.
- Um técnico autorizado em duas filiais só lista e atualiza as ordens atribuídas dentro do escopo permitido. Tentativas com URL direta, filtro, exportação, arquivo ou integração de outra empresa ou filial são bloqueadas e auditadas conforme a política.
- A matriz publica um fluxo e um modelo em Climatização. O cadastro e a identidade visual de Segurança permanecem governados por sua configuração. Ordens abertas usam a versão correta conforme a regra publicada.
- Um administrador sem autorização clínica tem acesso aos agregados permitidos. Uma consulta ao prontuário ou sua exportação só funciona sob autorização clínica explícita. O sistema registra concessão, consulta, alteração, exportação e revogação.
- Em modo avião, o técnico consulta a ordem já baixada, completa o checklist, fotografa, colhe assinatura e atualiza o status. Após reconectar, a ordem e suas evidências aparecem uma vez. Repetição, reinício do dispositivo, conflito de status e revogação do acesso têm resultados testados.
- A soma de faturamento e volume no painel da matriz bate com os lançamentos de origem e respeita os filtros por período, segmento e filial. Uma busca detalhada conserva o escopo original.
- Cada um dos oito segmentos vence seu cenário de aceitação, com registro de estado final, evidências, documentos e saldo ou pendência quando aplicável. Os caminhos exclusivos de PMOC, eSocial, selos, cascos, dimensionamento solar e demais funções específicas têm testes de autorização e disponibilidade no módulo responsável.

