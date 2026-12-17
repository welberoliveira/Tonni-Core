# Protótipo Tonni

O [catálogo](index.html) reúne 15 ambientes de demonstração. Cada produto tem entrada própria. O HTML, o CSS, o JavaScript, os dados de exemplo e os arquivos de marca são locais.

## Seis novos produtos

Execute o comando abaixo na raiz do Tonni Core para abrir o catálogo, o armazenamento e as capturas na mesma origem.

~~~powershell
python -m http.server 8094 --bind 127.0.0.1
~~~

Abra o [catálogo no servidor local](http://127.0.0.1:8094/prot%C3%B3tipo/). Nos produtos com tela de entrada, selecione um perfil, uma empresa e uma unidade de demonstração. Use o seletor no topo para trocar o perfil dentro do contexto. Em editais, a consulta é pública. Em videoconferência, use o seletor para alternar entre Organizador, Participante e Ouvinte.

| Produto | Roteiro de demonstração |
|---|---|
| [Logística](logistica/index.html#/entrar) | Em **Recebimento**, crie uma entrada com **Definir localização depois**. Aloque a entrada em **Estoque por lote**, crie um pedido, confirme a separação, gere romaneio e simule uma entrega. Registre uma ocorrência e confira o saldo e a movimentação em **Extrato do depositante**. |
| [Advocacia](advocacia/index.html#/entrar) | Cadastre cliente e processo, vincule uma publicação, atribua prazo, anexe uma minuta de exemplo e registre honorários. Compare a agenda e o histórico. Alterne para Cliente e abra o processo de exemplo para conferir que o relato sigiloso fica oculto. |
| [Contabilidade](contabilidade/index.html#/entrar) | Abra **Lançamentos contábeis**, escolha empresa e competência e tente salvar com valores diferentes para débito e crédito. Corrija e confira a atualização em **Razão**, **Balancete** e **DRE**. Troque de empresa para conferir o isolamento. |
| [Recarga de veículos](recarga/index.html#/entrar) | No perfil Motorista, abra **Mapa da rede**, selecione a Estação Parque das Águas e consulte os conectores. Tente usar o conector em manutenção e depois inicie uma sessão disponível. Encerre a sessão e confira consumo, valor e transação. No perfil Operador, consulte o monitoramento e o relatório de consumo. |
| [Busca de editais](editais/index.html#/editais) | Busque **equipamentos** nas esferas Municipal, Estadual e Federal. Abra um resultado, consulte **Documentos**, volte à lista e confira os filtros preservados. Exporte o recorte em CSV ou Excel. |
| [Videoconferência corporativa](videoconferencia/index.html#/reunioes) | Crie uma reunião com senha e aprovação. Abra a sala e alterne para Ouvinte. Preencha a pré-entrada e, como Organizador, admita o visitante, envie uma mensagem, abra salas simultâneas e encerre a reunião. Participe da sala de exemplo pelo código **TONNI-OPS**. |

**Mapa de telas** pesquisa por sistema de origem, tela, campo ou ação. **Exportar matriz JSON** gera os vínculos de origem, as rotas e o estado das ações do segmento. **Fluxo guiado** abre a sequência de etapas e **Ctrl+K** pesquisa dentro do produto. Consulte os totais, o alcance dos cenários e as pendências na [matriz de cobertura](<../Sistemas/Matriz de cobertura dos seis segmentos.md>).

Os registros criados e seus anexos ficam no IndexedDB do navegador. O menu **Opções → Restaurar dados** limpa os exemplos alterados no produto selecionado. A escolha do perfil e do contexto é demonstrativa. Recargas, pagamentos, mídia de reunião e retorno de serviços externos usam simulações locais.

Os seis produtos incluem exemplos nas listas e nos relatórios. O **Mapa de telas** mostra dados fictícios nas prévias e conserva os estados de carregamento, ausência de resultados e acesso restrito registrados nas fontes. A atualização importa os exemplos para ambientes já utilizados com identificadores próprios.

### Gerenciar registros

Nas listas de cadastro, **Editar** e **Excluir** ficam na coluna **Ações**, na linha de cada registro, e no cabeçalho do detalhe. Para perfis com permissão de escrita, os botões aparecem desabilitados quando a situação do registro ou um vínculo bloqueia uma ação. O motivo aparece logo abaixo. O diálogo de exclusão identifica o registro e pede confirmação. Ao concluir a edição ou a exclusão pela lista, os filtros são mantidos. Sessões, movimentações e pagamentos concluídos mantêm seu histórico. Na Busca de editais, o cadastro é o de alertas e a pesquisa pública tem ações de consulta e exportação.

No **Recebimento**, uma entrada **Aguardando alocação** ou **Alocada** pode ser editada ou excluída quando a quantidade original permanece em estoque e o lote está livre de vínculos e movimentações posteriores. O detalhe mostra o motivo quando as ações estão indisponíveis.

Nas prévias do Mapa de telas que representam cadastros, **Novo registro** cria um exemplo separado. Use **Editar** ou **Excluir** na linha ou junto ao registro selecionado. Quando existe uma rotina operacional correspondente, **Gerenciar registros** abre essa rotina. As capturas que exibem colunas ou ações de cadastro com o formulário fechado também podem ter campos de demonstração baseados nessas evidências.

### Verificação

Execute na raiz com Node.js e Chrome instalados. Defina **TONNI_CHROME** com o caminho do executável se necessário.

~~~powershell
node tests/prototipos-novos.mjs
~~~

O teste usa um perfil temporário do Chrome. Ele abre os seis produtos pelo catálogo em arquivo local, percorre menus, detalhes, históricos e as páginas do Mapa de telas. Exercita criação, consulta, edição e exclusão nas rotinas operacionais e nos cadastros das prévias. Também confere as quatro abas de cada resultado público e os quatro painéis da reunião de demonstração. Para regenerar a base após mudar as análises, execute **python tools/gerar-inventarios-tonni.py**.

## Óticas

Abra [Tonni Óticas](oticas/index.html#/entrar) pelo catálogo ou pelo servidor local. Selecione **Administrador**, **Ótica Horizonte** e **Matriz** para percorrer o roteiro completo.

1. Em **Clientes**, abra **Helena Ribeiro** e consulte **Receitas e exames**. Nesse detalhe, **Editar** aparece no cabeçalho. **Excluir** fica desabilitado com o motivo porque o cliente já tem vínculos.
2. Em **Ordens de serviço**, abra **OS 1044 · Armação Aurora**. Reserve as duas armações e consulte **Posição de estoque**. Para continuar, envie ao **Laboratório Prisma**, registre o recebimento e aprove a conferência do par.
3. Use **Criar venda** no detalhe da OS pronta. Escolha **Crediário** e duas parcelas. Em **Contas a receber**, faça uma baixa parcial e confira os efeitos no caixa, no relatório e no status da OS.
4. Em **Compras**, crie um pedido pela grade **Itens da compra**. Confirme **Lançar estoque do pedido** e **Lançar contas a pagar** em momentos distintos. Cada lançamento tem histórico e estorno próprio. Em **Contagens e ajustes**, crie uma sessão com vários produtos, confira as diferenças e aplique a contagem.
5. Em **Contas a receber**, crie duas parcelas pelo cadastro direto. Ao liquidar parte da primeira, escolha manter o saldo, somar à próxima, distribuir entre as próximas ou gerar outra parcela. Confira a grade de parcelas e o histórico. Em **Fluxo financeiro**, compare as previsões com o realizado no período.
6. Em **Pós-venda**, gere os acompanhamentos a partir das vendas de um período. Em **Campanhas**, estime o público, confira o consentimento de cada contato e simule o SMS para consultar seu histórico na ficha de cliente.
7. Use [Acompanhe seu óculos](oticas/index.html#/acompanhar?empresa=horizonte&codigo=OT-1042) para conferir etapa, prazo e saldo de um pedido fictício. Em uma ficha com **Capturar imagem**, gere o QR Code. No celular, abra a página Tonni por um endereço acessível aos dois aparelhos ou use o código no próprio navegador. Exporte o arquivo no celular e importe-o na janela de captura do computador para vincular a foto à ficha.

O **Mapa de telas** reúne 668 telas e estados de oito sistemas. O filtro **SSÓtica** abre os 183 estados internos com a descrição observada e um atalho para a rotina operacional correspondente. A exportação JSON registra os vínculos, as ações locais e os efeitos pendentes. [Inventário do segmento](../Sistemas/Analises/oticas/README.md) · [Cobertura frente à SSÓtica](../Sistemas/Analises/oticas/ssotica/comparativo-tonni.md#cobertura-no-protótipo)

**Editar** e **Excluir** ficam na linha ou no detalhe das rotinas que aceitam cadastro. Etapas confirmadas oferecem ações específicas como estorno ou reabertura, de acordo com a situação e os vínculos. Relatórios, históricos e consultas têm filtros, impressão ou exportação conforme a tela.

Os registros e os anexos ficam no IndexedDB do navegador. Mensagens, cobrança bancária, fiscal, ZEISS, vitrine e assinatura usam dados de demonstração. As remessas e os retornos usam o CSV de teste do Tonni. A captura móvel transfere o arquivo manualmente entre os navegadores. Os cadastros e os lançamentos financeiros ficam no contexto da empresa, com transferências entre caixas das suas lojas.

Para executar a auditoria, use `node tests/prototipos-novos.mjs` na raiz. Para regerar somente o catálogo de fontes do segmento, execute `python tools/gerar-inventarios-tonni.py --produto oticas`.

## Apresentação dos oito produtos anteriores

1. No catálogo, escolha um dos oito sistemas. O login já contém dados fictícios. Selecione **Administrador** ou **Técnico** e entre.
2. Como Administrador, escolha uma das duas empresas e confirme a matriz ou uma filial. Para apresentar o isolamento, volte à seleção de empresa e compare os painéis, as ordens e os relatórios. O perfil Técnico entra na unidade concedida e pode demonstrar a ordem atribuída.
3. Use **Fluxo guiado** para percorrer o caso de exemplo, do cadastro à conclusão. O **Mapa de telas** e a busca com **Ctrl+K** mostram as páginas do produto aberto.
4. Em Medicina e SST, abra **Atendimento clínico e prontuário** para ver o estado restrito e a demonstração da permissão clínica adicional.
5. No **Modo de campo**, use os estados de exemplo para apresentar checklist, fotos, assinatura, fila offline e reconexão.
6. Use **Suporte Técnico** no topo para abrir um chamado de demonstração. O link **Ver chamados** e o menu lateral abrem a lista da filial ativa. No detalhe, consulte o histórico e use **Responder ao chamado** para registrar uma mensagem com o nome do usuário, data e hora. Você pode anexar imagens e arquivos tanto ao abrir quanto ao responder, até 3 MB por envio. Abra a captura de exemplo do segmento ou baixe os arquivos anexados. Novos chamados, respostas e anexos ficam na aba, separados por segmento, empresa e filial.

## Telas dos oito produtos anteriores

| Entrada | Telas principais | Detalhes e formulários |
|---|---:|---:|
| [Catálogo público](index.html) | 1 | 0 |
| [Extintores](extintores/index.html#/login) | 58 | 104 |
| [Medicina e SST](sst/index.html#/login) | 66 | 129 |
| [Climatização](climatizacao/index.html#/login) | 62 | 110 |
| [Segurança eletrônica](seguranca/index.html#/login) | 53 | 91 |
| [Dedetização](dedetizacao/index.html#/login) | 54 | 94 |
| [Água e Gás](agua-e-gas/index.html#/login) | 54 | 90 |
| [Energia Solar](energia-solar/index.html#/login) | 53 | 86 |
| [Locação](locacao/index.html#/login) | 53 | 90 |
| **Total** | **454** | **794** |

A contagem mostra o catálogo completo com o perfil Administrador. Cada segmento tem duas empresas de exemplo. Cada empresa tem uma matriz e duas filiais. Sessões simuladas ficam separadas por produto na aba do navegador. Credenciais, dados, permissões, gravação, cálculos e integrações são demonstrativos.

[Identidade visual e arquivos de marca](<Identidade visual.md>) · [Plano dos segmentos independentes](<../Sistemas/Plano de implementação dos segmentos independentes.md>) · [Índice das análises](../Sistemas/Analises/README.md)
