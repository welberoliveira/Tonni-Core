# Plano do protótipo dos seis segmentos do Tonni

Desenvolver seis produtos navegáveis em **HTML, CSS e JavaScript nativo** no protótipo Tonni. Cada produto terá entrada própria, menu contextual e fluxos que podem ser percorridos do cadastro ou da consulta inicial até o resultado. A interface seguirá a identidade visual Tonni e usará dados fictícios que respondem às ações do usuário, como salvar um lançamento, atualizar uma entrega ou encerrar uma sala de teste. [Protótipo atual](../protótipo/README.md) · [Plano dos segmentos independentes](<Plano de implementação dos segmentos independentes.md>).

## Escopo e cobertura

As 18 análises são a base do escopo. A implementação cobre as telas, os estados, os campos editáveis e de leitura, as colunas, os filtros, as ações e os fluxos documentados. As contagens registram as ocorrências do levantamento. Uma tela do Tonni pode atender várias referências que tenham a mesma finalidade, desde que mantenha as diferenças de campos, permissões e comportamento. [Índice das análises](Analises/README.md).

| Segmento | Referências | Telas e estados internos | Ocorrências de campos e controles |
|---|---:|---:|---:|
| Logística | 3 | 242 | 989 |
| Advocacia | 3 | 120 | 494 |
| Contabilidade | 3 | 135 | 557 |
| Recarga de veículos elétricos | 3 | 47 | 194 |
| Busca de editais | 3 | 25 | 336 |
| Videoconferência corporativa | 3 | 22 | 55 |
| **Total** | **18** | **591** | **2.625** |

Criar uma **matriz de cobertura** no início da implementação. Cada ocorrência recebe o caminho da análise, o identificador de tela `P-` ou `S-` quando disponível e o vínculo com a captura. A matriz também registra rota Tonni, perfil, estado da tela, dados exibidos, formato, obrigatoriedade indicada, opções, valor inicial, validação, visibilidade condicional, ação disponível e caso de teste. Registrar colunas, ações e transições mesmo quando elas aparecem fora das tabelas de campos. As 618 capturas permitem conferir nomes e ordem visual, inclusive nas entradas públicas.

Por exemplo, a nova entrada manual do WMS Pro associa cliente ou depositante, produto, quantidade, custo, lote, datas e localização. A equivalência no Tonni precisa preservar o comportamento de **Definir localização depois** e demonstrar o resultado no estoque, com uma segunda etapa para a alocação. [WMS Pro · Recebimento · S-50](Analises/logistica/wms-pro/analise.md#s-50-recebimento-nova-entrada-manual).

Quando a fonte registra apenas um menu, um acesso restrito ou um campo cuja regra ficou a confirmar, a matriz conserva esse estado e aponta a decisão necessária. Isso se aplica, por exemplo, ao perfil operador do Apostol e às abas de detalhe do PNCP. O protótipo pode apresentar um cenário fictício equivalente com comportamento explicitamente definido na matriz. [Apostol CSMS](Analises/estacoes-de-recarga-de-veiculos-eletricos/apostol-csms/analise.md#pendências-de-cobertura) · [PNCP](Analises/busca-de-editais/pncp/analise.md#pendências-de-cobertura).

## Navegação e identidade visual

Adicionar ao catálogo Tonni uma seção com os seis novos produtos. Cada cartão abre a entrada do produto e conduz à seleção de perfil ou à consulta pública, conforme o domínio. Dentro da operação, exibir produto, empresa ou organização e unidade ativa. O menu lateral reúne as rotinas por assunto, com busca `Ctrl+K`, **Mapa de telas** e **Fluxo guiado** seguindo os padrões já disponíveis. Usar rotas com hash por produto para que links de detalhes, abas e filtros possam ser copiados ou reabertos. [Catálogo de telas](../protótipo/js/catalogo.js) · [Navegação atual](../protótipo/js/app.js).

| Padrão | Aplicação |
|---|---|
| Painel | Priorizar indicadores acionáveis, pendências e eventos recentes. Cada indicador abre a lista correspondente com o recorte aplicado. |
| Listas e detalhes | Manter busca, filtros e ordenação na barra da lista. Preservar página, filtros e posição ao voltar de um detalhe. Usar abas em registros com histórico, anexos e ações relacionadas. |
| Formulários | Agrupar campos em seções com rótulos visíveis, ajuda junto ao campo e mensagens de erro no ponto de preenchimento. Usar painel lateral para edição curta e página própria em operações com etapas. Recuperar o foco ao fechar uma janela. |
| Celular | Recolher o menu, redistribuir formulários em uma coluna e manter as ações primárias acessíveis. Priorizar cartões ou leitura horizontal controlada para tabelas densas. |
| Resposta da interface | Prever carregamento, lista vazia, busca sem resultados, falha recuperável, acesso restrito, confirmação e conclusão. Preservar dados preenchidos ao corrigir uma validação. |

Reaproveitar a marca Tonni, o azul-marinho `#0e2448`, o azul `#174b87` e os acentos laranja `#ff914d`. Trabalhar com superfícies claras, bordas leves, tipografia sem serifa e espaçamento consistente entre título, ações e conteúdo. Cada segmento terá um símbolo próprio e variações de destaque da mesma família. A navegação deve funcionar por teclado, com foco visível, estados identificáveis por texto e transições curtas que respeitem a preferência por movimento reduzido. [Identidade visual](<../protótipo/Identidade visual.md>) · [Tokens CSS existentes](../protótipo/identidade.css).

## Logística

**Menu proposto.** Operação de armazém, Transporte, Frota, Cadastros, Financeiro e Fiscal, Relatórios e Administração.

- **Armazém.** Recebimento manual e por documento, docas e agendamentos, devoluções, estoque por lote e local, paletes, transferências, inventário, pedidos, separação em ondas, expedição e embarques. Incluir o portal do cliente, faturamento de armazenagem, relatórios e auditoria.
- **Transporte e frota.** Cotação e tabela de frete, romaneio, planejamento de rotas e paradas, rastreio, aplicativo demonstrativo do motorista, comprovante de entrega, ocorrências, faturamento, vales, documentos de transporte e indicadores. Incluir veículos, motoristas, quilometragem, abastecimento, manutenção, checklists, despesas, receitas e lembretes.
- **Fluxo de aceite.** Receber um lote, alocá-lo, separar um pedido, gerar romaneio, simular a entrega e conferir a movimentação no estoque, no histórico do cliente e no relatório. Demonstrar um incidente de rota e a consulta filtrada da frota. [WMS Pro](Analises/logistica/wms-pro/analise.md) · [DotCompany Transportadora](Analises/logistica/dotcompany-transportadora/analise.md) · [Drivvo Frota](Analises/logistica/drivvo/analise.md).

## Advocacia

**Menu proposto.** Clientes e atendimentos, Processos, Publicações, Agenda e prazos, Documentos, Projetos e colaboração, Financeiro e Equipe.

- **Gestão do escritório.** Qualificação e triagem do cliente, processo novo e existente, importação de carteira, acompanhamento, publicação, prazo, audiência, andamentos, anexos e consulta do cliente por link. Preservar campos de número CNJ, área, tipo, fase, vara ou comarca, tribunal, partes, responsável, honorários e relato sigiloso.
- **Financeiro e colaboração.** Honorários e parcelas, cobrança, caixa, custo da hora, avisos, solicitações, aprovações e perfis da equipe. Incorporar os estados observados de conversas, projetos, tarefas, pesquisa, documentos e minutas, com exemplos locais para assistentes e automações.
- **Fluxo de aceite.** Cadastrar cliente e processo, vincular uma publicação fictícia, atribuir um prazo, anexar uma minuta e registrar um honorário. Conferir agenda, histórico e dados que aparecem para equipe e cliente, inclusive o estado de acesso ao relato sigiloso. [ADVOCACIA (Fragasoft)](Analises/advocacia/fragasoft/analise.md) · [Painel Adv](Analises/advocacia/painel-adv/analise.md) · [Judite](Analises/advocacia/judite/analise.md).

## Contabilidade

**Menu proposto.** Carteira, Contábil, Fiscal, Financeiro, Folha, Patrimônio, Obrigações, Documentos e Relatórios.

- **Escrituração e relatórios.** Empresas, plano de contas, centros de custo, competência, lançamentos em partidas dobradas, balancete, DRE, razão, diário, balanço, provisões e encerramento. Replicar os estados de consulta, parametrização, filtros e relatórios por empresa e período.
- **Rotinas complementares.** Notas e caixa fiscal, obrigações e calendário, documentos e XML, contas a pagar e receber, bancos, conciliação, encontro de contas, funcionários, folha, ativo e rotinas de SPED observadas. Incluir o relacionamento com empresas clientes e o portal contábil de leitura.
- **Fluxo de aceite.** Abrir uma empresa, registrar um lançamento com empresa, data, documento, histórico, contas, natureza e valor. Validar o equilíbrio entre débito e crédito no cenário demonstrativo e conferir a atualização do razão, balancete e DRE no período correto. [FullContab](Analises/contabilidade/fullcontab/analise.md) · [DotCompany Contador](Analises/contabilidade/dotcompany-contador/analise.md) · [Orizon Gestão](Analises/contabilidade/orizon-gestao/analise.md).

## Recarga de veículos elétricos

**Menu proposto.** Estações, Monitoramento, Sessões, Motoristas, Tarifas e pagamentos, Benefícios, Relatórios e Administração.

- **Operação e motorista.** Hierarquia de estação, modelo, carregador e conector. Exibir potência, tipo de conector, disponibilidade, tarifação, mapa, seleção de plug, instruções, sessão de recarga e histórico. Incluir filtros por equipamento, usuário, situação e período nos estados em que aparecem.
- **Gestão.** Usuários e grupos, carteira, pedidos, transações, faturas, pagamentos, cartões, cupons, Recarga+, Sala VIP, receitas, estatísticas, mensagens, guias de integração e ajustes observados. Centralizar os eventos simulados de conexão, início, pausa, falha e encerramento da recarga.
- **Fluxo de aceite.** Selecionar estação e conector como motorista, consultar tarifa, iniciar e encerrar a sessão simulada. Conferir duração, consumo, valor de demonstração e disponibilidade no histórico do motorista e no painel do operador. [AGL Recarga](Analises/estacoes-de-recarga-de-veiculos-eletricos/agl-recarga/analise.md) · [LinkChargeHub](Analises/estacoes-de-recarga-de-veiculos-eletricos/linkchargehub/analise.md) · [Apostol CSMS](Analises/estacoes-de-recarga-de-veiculos-eletricos/apostol-csms/analise.md).

## Busca de editais

**Menu proposto.** Editais e avisos, Atas, Contratos, Sessões públicas e Alertas.

- **Pesquisa.** Palavra-chave, objeto, número e ano, órgão, unidade ou UASG, esfera municipal, estadual e federal, UF, município, situação, modalidade, instrumento, período, julgamento, fonte, modo de disputa e demais refinamentos observados. Incluir pesquisa textual por tipo de descrição, ordenação, filtros ativos, limpeza, paginação e exportações previstas nas telas.
- **Detalhe.** Organizar identificação, publicação e datas, órgão, objeto, itens, documentos e andamento conforme a fonte. Incluir as variações de consulta de sessão, ata e contrato, assim como os estados de carregamento, indisponibilidade e divergência entre fontes quando pertinentes ao cenário.
- **Fluxo de aceite.** Aplicar os mesmos critérios a amostras municipal, estadual e federal. Conferir o conjunto de resultados, abrir um processo, consultar um anexo de exemplo, voltar à lista com os filtros preservados e exportar o recorte disponível. [PNCP](Analises/busca-de-editais/pncp/analise.md) · [Compras.gov.br](Analises/busca-de-editais/compras-gov-br/analise.md) · [Portal de Compras Públicas](Analises/busca-de-editais/portal-de-compras-publicas/analise.md).

## Videoconferência corporativa

**Menu proposto.** Reuniões, Participar, Sala, Preferências e Administração da reunião.

- **Entrada e dispositivos.** Criar sala, participar por link ou código, definir nome e papel, ajustar proteção, pré-visualizar áudio e vídeo, escolher dispositivos e abrir a sala como organizador, participante ou ouvinte. Incluir estados de conexão, dispositivos indisponíveis e permissões de entrada.
- **Reunião e colaboração.** Barra de chamada, participantes, chat, reações, mão levantada, layouts, quadro branco, compartilhamento, gravação e salas simultâneas. Cobrir os controles de moderação, espera e preferências observados. Salas simultâneas devem demonstrar duração, distribuição, mensagem de boas-vindas e as opções de retorno ou escolha de sala.
- **Fluxo de aceite.** Criar reunião protegida, entrar como ouvinte, alternar papéis simulados, admitir um participante, usar chat de teste, criar salas simultâneas e encerrar a reunião. Conferir a diferença entre os controles disponíveis a cada papel. [MiroTalk SFU](Analises/comunicacao-corporativa-por-videochamada/mirotalk-sfu/analise.md) · [plugNmeet](Analises/comunicacao-corporativa-por-videochamada/plugnmeet/analise.md) · [kMeet](Analises/comunicacao-corporativa-por-videochamada/kmeet/analise.md).

## Arquitetura do protótipo

1. **Entradas e estrutura comum.** Cada segmento ganha um `index.html` próprio e registra suas rotas, menus, perfis e dados no catálogo. Extrair componentes reutilizáveis de tabela, busca, formulário, calendário, diálogo, abas, mapa e relatório dos padrões já usados. Usar HTML semântico, CSS em camadas e módulos JavaScript com carregamento por segmento.
2. **Configuração e regras.** Declarar telas, filtros, colunas, campos e permissões em configuração. Implementar nas regras do domínio as transições que dependem de mais de um registro, como alocação do estoque, partidas dobradas, recarga e admissão na chamada. O mesmo estado deve alimentar a lista, o detalhe, o painel e a exportação.
3. **Dados e persistência.** Preparar base inicial versionada por segmento, empresa e unidade, com perfis e registros fictícios suficientes para demonstrar filtros positivos e negativos. Guardar a sessão demonstrativa em `sessionStorage` e os registros e anexos locais em `IndexedDB`. Oferecer restauração dos dados de exemplo por produto e validar o contexto também em links diretos.
4. **Integrações demonstrativas.** Simular rastreio, documentos fiscais, publicações, retornos oficiais, carregadores, pagamentos e chamadas com eventos previsíveis. Toda ação simulada apresenta o retorno correspondente na interface, incluindo sucesso, falha e indisponibilidade. Usar arquivos de exemplo para consulta e exportação nos formatos levantados. A sala usa participantes e mídia simulados para testar controles, papéis e estados sem depender de convidados.

## Sequência de desenvolvimento e aceite

| Etapa | Entrega | Critério de saída |
|---|---|---|
| 1. Inventário executável | Matriz das 18 análises com evidência, rota, estados, campos e critérios de teste. | Cada ocorrência tem um destino ou uma pendência de evidência identificada. |
| 2. Navegação e componentes | Seis entradas, identidade visual, perfis, menu, busca, listas, formulários e base de dados de exemplo. | Links diretos, voltar, trocar contexto e retomar filtros funcionam nos seis produtos em telas grandes e pequenas. |
| 3. Fluxos demonstráveis | Um fluxo de ponta a ponta por segmento usando dados persistidos e atualizando as telas relacionadas. | Os seis cenários de aceite deste plano passam do início ao resultado, incluindo uma condição de erro recuperável por segmento. |
| 4. Cobertura integral | Demais rotas, perfis, ações, filtros, variações de formulário e relatórios do inventário. | Todos os itens com evidência suficiente estão ligados a um cenário conferido. Cada estado restrito ou pendente tem tratamento registrado. |
| 5. Revisão e entrega | Protótipo estático executável, matriz preenchida, roteiro de demonstração e guia de execução e reinício dos dados. | Conferir links e telas nos tamanhos de celular, tablet e desktop. Testar teclado, isolamento entre empresas e segmentos, consistência dos totais, anexos e exportações, além das rotas dos produtos existentes. |

O critério de conclusão é **cobertura rastreável do inventário**, com verificação dos resultados de cada ação. Uma rota entra como coberta quando abre no perfil esperado, apresenta seus campos e controles, mantém o estado da navegação e registra o efeito previsto nos dados do cenário demonstrativo.
