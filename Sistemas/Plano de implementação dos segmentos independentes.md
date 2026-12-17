# Plano de implementação dos segmentos independentes do Tonni

## Descrição atualizada

O **Tonni** reúne oito sistemas web de gestão operacional independentes. Cada segmento tem login próprio, atende várias empresas e organiza as operações de cada empresa entre sua matriz e suas filiais. Os perfis **Administrador** e **Técnico** trabalham apenas nas empresas e filiais para as quais receberam acesso.

Os sistemas reutilizam componentes, telas e serviços internos, como autenticação, cadastros, relatórios, anexos e auditoria. Cada segmento mantém seus usuários, clientes, processos, indicadores e integrações no próprio ambiente. A matriz de uma empresa consolida apenas suas filiais naquele segmento.

## 1. Mudança de modelo

O [plano original](<Plano de desenvolvimento Tonni.md#escopo-funcional-por-segmento>) e o [inventário das análises](Analises/README.md) continuam como referência dos fluxos de cada área. Na pasta examinada, o ponto de partida executável é o [protótipo estático](../protótipo/index.html). Ele concentra login, permissões, busca e relatórios em uma matriz global e usa exemplos de uma empresa em vários segmentos. A mudança envolve reorganizar o protótipo e usar a nova estrutura como base do sistema de produção.

| Tema | Comportamento esperado |
|---|---|
| Segmento | Cada segmento é um produto independente, com login, navegação, empresas, relatórios, arquivos e integrações próprios. |
| Empresa | Cada produto atende várias empresas isoladas. A mesma empresa jurídica pode se cadastrar em dois produtos por processos independentes. Cadastro, usuários e permissões são mantidos em cada produto. |
| Matriz e filiais | A matriz pertence a uma empresa dentro de um produto. O administrador autorizado pode gerir as filiais dessa empresa e consolidar os respectivos indicadores. |
| Recursos comuns | A equipe reaproveita o código dos componentes, contratos e serviços. Cada uso recebe contexto e credenciais do produto responsável. |
| Clientes operacionais | A ficha do cliente é única dentro de uma empresa em um segmento. Contatos, endereços e dados operacionais ficam no contexto da filial responsável. |
| Acesso | Os dois perfis de negócio são Administrador e Técnico. Cada vínculo é concedido no segmento e na empresa, com filiais e ações autorizadas. |

## 2. Endereços, navegação e login

A página inicial `tonni.com.br/` será um catálogo público com oito botões de acesso. Seu conteúdo se limita à apresentação dos produtos e aos links para os respectivos logins. Dentro do sistema, a navegação mostra a marca Tonni, o nome do produto, a empresa selecionada e a filial atual. A seleção de empresa ou filial opera dentro do segmento em uso.

| Produto | Entrada por pasta | Área autenticada proposta |
|---|---|---|
| Manutenção, inspeção e recarga de extintores | `tonni.com.br/extintores/` | `extintores.tonni.com.br` |
| Medicina e segurança do trabalho | `tonni.com.br/sst/` | `sst.tonni.com.br` |
| Climatização | `tonni.com.br/climatizacao/` | `climatizacao.tonni.com.br` |
| Segurança eletrônica | `tonni.com.br/seguranca/` | `seguranca.tonni.com.br` |
| Dedetização | `tonni.com.br/dedetizacao/` | `dedetizacao.tonni.com.br` |
| Distribuição de água e gás | `tonni.com.br/agua-e-gas/` | `agua-e-gas.tonni.com.br` |
| Energia solar | `tonni.com.br/energia-solar/` | `energia-solar.tonni.com.br` |
| Locação de equipamentos | `tonni.com.br/locacao/` | `locacao.tonni.com.br` |

**Decisão proposta.** Manter as pastas como endereços de entrada e direcionar cada uma ao login em um subdomínio próprio. Isso dá a cada produto uma origem distinta no navegador e permite separar cookies, armazenamento local e cache de campo. O endereço exibido após entrar será o do produto. Uma configuração de cookies por caminho, sozinha, oferece isolamento fraco entre aplicativos na mesma origem. [RFC 6265, seção 8.5](https://www.rfc-editor.org/rfc/rfc6265.html#section-8.5) · [Política de mesma origem](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Same-origin_policy).

### Entrada e seleção de contexto

1. O usuário abre a entrada do segmento e vê a identidade e o login daquele produto.
2. O provedor autentica a identidade no realm do produto. Convite, recuperação de acesso, MFA, sessão e tema usam a configuração desse realm.
3. O aplicativo carrega os vínculos ativos da identidade naquele produto. Com uma única empresa autorizada, o usuário avança direto. Com mais de uma, escolhe entre as empresas em que o vínculo está ativo. Convites pendentes seguem pelo fluxo de aceite.
4. Dentro da empresa, o aplicativo abre a filial permitida ou oferece as filiais autorizadas. Uma troca de empresa recarrega a lista de filiais e limpa navegação, filtros e resultados do contexto anterior.
5. O usuário retorna ao endereço interno pretendido se tiver acesso. Cada produto possui seu próprio logout. Para usar outro, a pessoa abre a respectiva entrada e autentica a conta daquele produto.

### Autenticação de produção

- Propor um realm Keycloak e clientes OpenID Connect exclusivos por produto. Reutilizar a aplicação de autenticação, o tema-base, os componentes de formulário e o serviço de e-mail. A identidade de negócio usa o par emissor e identificador do usuário. Um mesmo e-mail pode ter contas distintas em segmentos diferentes.
- Usar fluxo Authorization Code com PKCE. Configurar callbacks, remetente e modelos de mensagem por produto. Validar assinatura, emissor, audiência e validade dos tokens no ponto de uso. O backend obtém os vínculos atuais e verifica a autorização antes de ler ou gravar dados. [Conceitos de realm no Keycloak](https://www.keycloak.org/docs/latest/server_admin/index.html#core-concepts-and-terms) · [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html).
- Usar sessão web com cookie restrito ao host, proteção contra CSRF e URLs de retorno internas ao produto. Restringir o acesso do navegador à API à origem do produto. Escopar códigos de convite e recuperação ao produto e invalidar seu uso após conclusão ou vencimento. Revogar o vínculo e a sessão aplicável quando a conta perder acesso.
- Confirmar o primeiro administrador por um fluxo de provisionamento do próprio produto. Cada novo cadastro cria uma empresa, uma sede e um vínculo administrativo. Convites posteriores concedem acesso apenas à empresa e às filiais indicadas. A seleção pelo mesmo e-mail dentro de um produto depende de convites aceitos em cada empresa.

## 3. Perfis e permissões

| Ação | Administrador | Técnico |
|---|---|---|
| Empresas | Gerencia a empresa na qual tem vínculo administrativo. | Acessa a empresa em que recebeu vínculo ativo. |
| Matriz e filiais | Configura a sede e as filiais da empresa. A consolidação inclui somente as filiais autorizadas. | Acessa apenas as filiais concedidas. |
| Usuários e permissões | Convida usuários, altera permissões e revoga vínculos dentro da empresa. | Usa os acessos concedidos. |
| Cadastros e relatórios | Configura cadastros, relatórios, campos, aprovações e modelos da empresa no segmento. | Usa cadastros e relatórios permitidos. A exportação exige permissão específica. |
| Operação | Consulta e administra as operações da empresa conforme as permissões. | Atualiza apenas as ordens ou tarefas atribuídas a ele no contexto autorizado. |
| Prontuários em SST | Acesso condicionado a uma autorização clínica específica. | Acesso condicionado a uma autorização clínica específica. |

A autorização clínica de SST é uma permissão adicional revisada por responsável habilitado dentro da empresa. Ela permite representar profissionais autorizados usando os dois perfis de negócio definidos. Aprovação, consultas de dados protegidos, alterações, exportações e mudanças de acesso são auditadas na empresa responsável.

A regra de autorização usa **produto, empresa, filial, ação e registro**. As permissões são avaliadas no servidor para tela, API, busca, exportação, arquivo e sincronização. O perfil técnico passa também pela verificação de atribuição da tarefa, inclusive ao concluir uma operação iniciada offline.

## 4. Arquitetura, dados e reaproveitamento

### Aplicações e serviços

- Manter a base tecnológica prevista de React, TypeScript, ASP.NET Core e PostgreSQL. Organizar os contratos de aplicação em pacotes compartilhados de interface, autenticação, autorização, arquivos, relatórios, notificações, auditoria, agenda e sincronização.
- Criar uma instância web e uma API configuradas para **um produto por implantação**. Cada produto registra somente seus módulos, rotas e integrações. O segmento é definido pelo host e pela configuração validada na inicialização. O contexto informado pelo navegador passa pela verificação de vínculo.
- Reutilizar a mesma base de formulários e relatórios por meio de configuração de tema, textos, campos, permissões e regras. Exemplos de domínio, como PMOC em Climatização, MIP em Dedetização e selos em Extintores, permanecem nos módulos responsáveis.
- Adotar contratos versionados para componentes e APIs. Uma atualização em recurso comum é testada com os oito produtos. Cada produto publica a versão validada e pode reverter a sua implantação de forma independente.

### Modelo de dados

Propor um banco por segmento, com credenciais e migrações próprias. Os bancos podem ficar na mesma infraestrutura PostgreSQL quando a segregação de papéis, conexões e backups estiver configurada. Dentro do banco do produto, isolar empresas e filiais por integridade referencial e políticas por linha. Revogar o privilégio padrão de conexão concedido a PUBLIC nos bancos de negócio e conceder acesso aos papéis do produto correspondente. Separar o proprietário das tabelas e a identidade de migração do papel de execução, que opera sob as políticas por linha. [Privilégios no PostgreSQL](https://www.postgresql.org/docs/18/ddl-priv.html) · [Políticas por linha no PostgreSQL](https://www.postgresql.org/docs/18/ddl-rowsecurity.html).

| Entidade | Regra de escopo |
|---|---|
| `empresa` | Cadastro do contratante no produto. Identificadores legais e comerciais são validados dentro desse banco. |
| `unidade_empresa` | Unidade da empresa, com tipo matriz ou filial. O provisionamento cria a empresa com sua matriz na mesma transação. A restrição de unicidade impede criar outra matriz, e a chave estrangeira vincula cada filial à empresa. |
| `usuario_produto` e `vinculo_empresa` | Identidade do realm e vínculo com empresa, perfil e situação. Filiais e ações ficam em concessões vinculadas. |
| `cliente` e `cliente_contexto` | Ficha e deduplicação dentro de uma empresa do produto. O contexto liga a ficha à filial e mantém seus contatos e endereços. |
| Ordens, pedidos, projetos e lançamentos | Pertencem à empresa e à filial de origem. Chaves compostas validam que os vínculos apontam para registros da mesma empresa e filial quando a operação é local. |
| Configurações e modelos | Campos obrigatórios, etapas, aprovações, documentos e regras ficam na empresa do produto, com versão preservada nos registros emitidos. |
| Arquivos, relatórios e auditoria | Os registros e permissões incluem empresa e filial quando pertinente. O relatório da empresa usa apenas a projeção do produto em uso. |

- Separar armazenamento de arquivos, filas, credenciais de integração, índices de busca e chaves de cache por produto. Dentro do produto, registrar empresa e filial em tarefas, notificações, exportações e eventos de integração.
- Preferir entregas de arquivos por autorização verificada no momento do acesso e links temporários restritos ao registro. Chaves de idempotência, retentativas e filas usam o contexto do produto e da empresa para evitar colisões.
- Proteger relatórios administrativos e clínicos com projeções próprias. Relatórios consolidados agregam volume de ordens, prazos, faturamento e pendências da empresa selecionada, com filtros de filial e período. A exportação usa o mesmo recorte da consulta.
- Escopar o modo de campo ao produto, usuário, empresa e filial. Ao reconectar, a API verifica vínculo, atribuição e versão da ordem. Operações pendentes de outro contexto ficam separadas e somente voltam a sincronizar quando o contexto e a autorização correspondem.

## 5. Alterações no protótipo existente

O protótipo será a primeira entrega revisada do plano. A navegação e os estados continuam demonstrativos, com empresas, usuários e registros fictícios.

| Arquivo ou área | Alteração |
|---|---|
| [Página inicial](../protótipo/index.html) | Substituir o painel de matriz global por catálogo público com oito entradas de login. Endereços globais antigos de painel, busca e relatório conduzem ao catálogo. |
| [Catálogo de telas](../protótipo/js/catalogo.js) | Transformar o catálogo central em composição reutilizável por produto. Instanciar login, recuperação, confirmação, convite, empresa, filiais, usuários, permissões, auditoria, notificações, relatórios e busca dentro do segmento. |
| [Navegação e contexto](../protótipo/js/app.js) | Usar um único produto ativo por entrada. Trocar links da matriz global por links internos do segmento. Busca e mapa de telas abrangem o produto atual. O cabeçalho exibe empresa e filial. |
| Entradas dos oito produtos | Abrir a demonstração pelo login próprio e encaminhar para seleção de empresa, filial e painel. Links de detalhe seguem dentro do produto e recuperam o destino depois da entrada demonstrativa. |
| Fluxos e dados fictícios | Preservar os fluxos específicos. Criar pelo menos duas empresas de demonstração por produto, cada uma com sua matriz e filiais. Usar amostras que permitam conferir o isolamento mesmo quando nome, e-mail ou identificador de exemplo coincidirem. |
| Permissões em SST | Mostrar Administrador e Técnico no seletor. Demonstrar o acesso clínico com a autorização adicional aplicada ao perfil pertinente na empresa de exemplo. |
| [Guia do protótipo](../protótipo/README.md) | Documentar entradas, perfis de exemplo, fluxos e contagem atualizada de telas após a revisão. |

## 6. Sequência de implementação

| Etapa | Entrega | Critério de saída |
|---|---|---|
| 1. Fixar contratos e escopos | Aprovar registro dos oito produtos, rotas, entidades, papéis, políticas e catálogo de componentes reutilizados. Inventariar todas as referências globais no protótipo. | Cada tela e operação possui proprietário e escopo definidos. Os fluxos específicos das análises permanecem associados ao segmento de origem. |
| 2. Revisar o protótipo | Implementar catálogo público, logins por produto, seleção de empresa e filial, administração e relatórios contextualizados com dados fictícios. | Navegar pelos oito logins, alternar empresas e filiais dentro do mesmo segmento e percorrer os fluxos guiados. Links antigos da matriz global conduzem ao catálogo. |
| 3. Preparar a base produtiva | Criar configuração e implantação por produto, realms, APIs, bancos, migrações, permissões por linha, auditoria, arquivos e provisionamento. | Confirmar isolamento entre produtos, empresas e filiais com testes de integração. Usuário repetido em produtos diferentes tem sessões e vínculos independentes. |
| 4. Validar dois produtos piloto | Usar Segurança Eletrônica para testar ordem atribuída e SST para testar prontuário, auditoria e autorização clínica. | Cada piloto atende duas empresas independentes. Cada empresa opera com matriz e filiais, dois perfis e relatórios do próprio negócio. |
| 5. Replicar e homologar os oito | Aplicar a base aos outros seis produtos, ajustar identidade visual e testar integrações e fluxos de cada domínio. | Percorrer os oito fluxos operacionais e verificar login próprio, cadastros, operação, relatórios e modo de campo onde aplicável. |
| 6. Publicar por produto | Ativar oito entradas públicas, monitorar sessões, erros de autorização, filas e integrações por produto. Documentar restauração e reversão por implantação. | Todos os produtos passam pelos cenários de separação e os endereços publicados levam ao login correto. |

**Transição dos dados.** A base verificada contém dados fictícios no protótipo. A revisão substitui esses exemplos por conjuntos próprios de cada produto. O plano original fica como referência histórica dos fluxos específicos, com um aviso que direciona para esta arquitetura.

## 7. Cenários de aceite

| Cenário | Resultado esperado |
|---|---|
| Abrir o catálogo público | As oito entradas levam aos logins correspondentes. A página apresenta os produtos e seus acessos públicos. |
| Usar o mesmo e-mail em Segurança e Dedetização | Cada produto exige sua autenticação. Um convite emitido por Segurança concede vínculo somente em Segurança. Sair de Segurança preserva a sessão já aberta em Dedetização. |
| Cadastrar o mesmo CNPJ em dois produtos | Cada cadastro mantém matriz, filiais, usuários, clientes, permissões e relatórios próprios. Atualizar uma filial em um produto altera apenas seu registro. |
| Administrador com vínculo em uma empresa | O painel lista a empresa do vínculo. Consultas, URL direta, exportações e arquivos de outra empresa são bloqueados. |
| Administrador com vínculos em duas empresas | Cada seleção carrega as filiais e os resultados da empresa correspondente. Um relatório consolidado soma apenas a empresa selecionada. |
| Técnico recebe acesso a uma filial e a uma ordem | O técnico consulta a filial permitida e atualiza apenas a ordem atribuída. Trocar o identificador da filial ou da ordem por outro fora do seu escopo retorna acesso negado. |
| Técnico perde atribuição durante operação offline | A API rejeita a gravação fora do escopo na reconexão. O aplicativo informa o estado da operação e mantém separada a fila de outro produto. |
| Administrador de SST consulta prontuário | A consulta exige autorização clínica explícita. A trilha registra consulta, alteração, exportação e concessão ou revogação dessa autorização. |
| Financeiro, relatórios e arquivos de filiais | A matriz consolida as filiais da própria empresa dentro do segmento. O acesso a cada documento e exportação é validado no contexto de origem. |
| Alterar uma tela comum | A nova versão é testada nos oito produtos. Cada produto mantém campos, permissões, aparência e regras próprios e atualiza na sua implantação. |

