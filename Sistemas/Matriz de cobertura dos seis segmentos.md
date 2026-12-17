# Matriz de cobertura dos seis protótipos do Tonni

A matriz registra as ocorrências de cada uma das 18 análises. Abra o **Mapa de telas** para pesquisar por sistema de origem, tela, campo ou ação e navegar para a rota correspondente. O botão **Exportar matriz JSON** inclui os rótulos, os tipos, a obrigatoriedade indicada, as opções e observações de formato, os vínculos com linha e captura da origem, o perfil quando documentado, a rota e a classificação da ação. As 27 entradas públicas são adicionais às 591 telas e estados internos do plano. [Plano do protótipo](<Plano do protótipo dos seis segmentos.md>) · [Índice das análises](Analises/README.md).

| Segmento | Internas | Públicas | Campos e controles | Ações da tela | Colunas |
|---|---:|---:|---:|---:|---:|
| [Logística](../protótipo/logistica/index.html#/mapa) | 242 | 4 | 989 | 3.931 | 311 |
| [Advocacia](../protótipo/advocacia/index.html#/mapa) | 120 | 3 | 494 | 883 | 435 |
| [Contabilidade](../protótipo/contabilidade/index.html#/mapa) | 135 | 5 | 557 | 1.870 | 443 |
| [Recarga de veículos](../protótipo/recarga/index.html#/mapa) | 47 | 3 | 194 | 364 | 260 |
| [Busca de editais](../protótipo/editais/index.html#/mapa) | 25 | 3 | 336 | 279 | 0 |
| [Videoconferência corporativa](../protótipo/videoconferencia/index.html#/mapa) | 22 | 9 | 55 | 344 | 0 |
| **Total** | **591** | **27** | **2.625** | **7.671** | **1.449** |

Os totais são ocorrências das fontes e incluem repetições. Os controles recorrentes registrados fora das telas são preservados no cadastro da respectiva fonte e aparecem na prévia. As seis bases foram geradas dos arquivos de análise e mantêm 618 vínculos para capturas locais. [Bases por segmento](../protótipo/js/novos/inventarios/) · [Gerador do inventário](../tools/gerar-inventarios-tonni.py).

## Como interpretar a cobertura

- **Representação estrutural.** A rota do Mapa de telas abre uma prévia com os campos, seções, colunas e ações observadas. A configuração conserva os rótulos de origem e suas observações. Quando a análise não informa opções suficientes para simular uma seleção, a prévia apresenta uma opção de exemplo.
- **Navegação relacionada.** O controle abre outra prévia ou uma rotina Tonni relacionada. A relação é baseada no rótulo da ação e na correspondência encontrada no segmento.
- **Controle local.** A ação produz um efeito de demonstração na prévia, como salvar ou remover um preenchimento, trocar a apresentação da tabela ou exportar os campos registrados.
- **Efeito próprio pendente.** O controle aparece na prévia e seu comportamento específico na origem permanece por implementar ou conferir. A matriz permite localizar essas ocorrências pelo sistema, tela e rótulo.
- **Pendência de evidência.** A origem registra limitação de acesso, de perfil ou de dado. Esses casos aparecem no rodapé do Mapa de telas e no JSON da fonte. O protótipo tem exemplos próprios para o operador de recarga e para recuperar o carregamento de um edital. [Apostol CSMS](Analises/estacoes-de-recarga-de-veiculos-eletricos/apostol-csms/analise.md#pendências-de-cobertura) · [PNCP](Analises/busca-de-editais/pncp/analise.md#pendências-de-cobertura).

| Segmento | Navegação relacionada | Controle local | Efeito próprio pendente |
|---|---:|---:|---:|
| Logística | 1.692 | 396 | 1.843 |
| Advocacia | 223 | 194 | 466 |
| Contabilidade | 647 | 165 | 1.058 |
| Recarga de veículos | 182 | 52 | 130 |
| Busca de editais | 68 | 31 | 180 |
| Videoconferência corporativa | 115 | 6 | 223 |
| **Total** | **2.927** | **844** | **3.900** |

## Verificação executada

A automação no Chrome percorre 618 rotas de prévia. Ela compara a presença de 2.625 campos e controles, de cada uma das 7.671 ações registradas por tela e de 1.449 colunas com os dados extraídos. Também verifica os fluxos de domínio abaixo. A equivalência individual de validações, permissões, transições e saídas dos sistemas de origem segue a classificação exportada e permanece aberta onde o efeito próprio está pendente. [Teste de navegador](../tests/prototipos-novos.mjs) · [Guia de execução e roteiros](../protótipo/README.md).

| Segmento | Fluxo conferido |
|---|---|
| Logística | Validação de localização, entrada, alocação, separação, romaneio, entrega, autorização simulada de documento, ocorrência, extrato, saldo, filtro de frota, transferência e persistência. |
| Advocacia | Cliente, processo, publicação, prazo, leitura de anexo, honorários, escopo de cliente, edição de projeto e conversa. |
| Contabilidade | Validação de partidas dobradas, atualização do razão, balancete e DRE, isolamento por contexto, liquidação e conciliação. |
| Recarga | Seleção de estação no mapa demonstrativo, conector indisponível, início, pausa, retomada, encerramento, consumo, transação e relatório. |
| Editais | Pesquisa nas três esferas, detalhe, anexo, retorno aos filtros, CSV, Excel, lista vazia e retentativa. |
| Videoconferência | Senha, espera, admissão, papéis, chat, salas simultâneas e encerramento. |

A execução também cobre o catálogo com 14 entradas, login e Mapa de telas dos oito produtos anteriores, seleção no menu móvel, busca por teclado, etapas guiadas e restauração dos dados com isolamento entre produtos. Os painéis foram conferidos em janelas de 390, 768 e 1.366 pixels.

## Auditoria de dados e cadastros no catálogo local

| Segmento | Telas de menu | Detalhes com histórico | CRUD operacional | Operações transacionais | CRUD nas prévias | Atalhos para rotinas Tonni |
|---|---:|---:|---:|---:|---:|---:|
| Logística | 21 | 24 | 12 | 2 | 54 | 2 |
| Advocacia | 14 | 17 | 10 | 0 | 38 | 17 |
| Contabilidade | 19 | 19 | 12 | 0 | 17 | 5 |
| Recarga de veículos | 16 | 18 | 7 | 2 | 10 | 5 |
| Busca de editais | 8 | 2 | 1 | 0 | 0 | 0 |
| Videoconferência corporativa | 6 | 3 | 1 | 0 | 0 | 3 |
| **Total** | **84** | **83** | **43** | **4** | **119** | **32** |

Os testes conferem os links das 618 prévias paginadas no Mapa de telas e validam os dados após reabrir cada registro alterado. A busca de editais passou pela abertura de 48 detalhes de consulta, suas 192 abas e quatro retentativas. Na sala de demonstração, foram conferidos os exemplos de participantes, chat, quadro branco e salas simultâneas. [Teste de abertura e dados](../tests/prototipos-previews.mjs) · [Cenários de CRUD operacional](../tests/prototipos-crud.mjs).
