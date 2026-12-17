# Levantamento funcional de óticas

O [plano do protótipo de Óticas](<../../Plano do protótipo de Óticas.md>) usa este inventário como base para rotas, campos, CRUD e cenários de aceite.

## Acesso e cobertura

Conferência em 01/12/2026. Cada ficha mantém o modelo de inventário do projeto com identificadores, caminho, campos, tipos, obrigatoriedade visível, opções, controles, dependências e pendências. Uma tela pode ter vários estados, como inclusão, edição, seleção de filial ou aba. Os campos repetidos em estados distintos contam como ocorrências.

| Sistema | Páginas públicas | Telas ou estados internos | Campos e controles nas tabelas do inventário | Acesso |
|---|---:|---:|---:|---|
| [LinceIA](linceia/analise.md) | 7 | 101 | 799 | Teste ativo usado na conferência anterior, com cenários gravados em conta de teste. |
| [ÓTICAS (Fragasoft)](fragasoft/analise.md) | 2 | 57 | 219 | Demo pública em português, com dados fictícios e cadastros em leitura. |
| [Brnamgy Optical Stores](brnamgy/analise.md) | 2 | 72 | 191 | Demo pública em inglês, com sede e três filiais. Reinicialização diária anunciada. |
| [Be-Focus](be-focus/analise.md) | 2 | 52 | 428 | Demo pública em inglês, com dados fictícios e ações simuladas. |
| [OpticHub](optichub/analise.md) | 6 | 0 | 10 | Formulário com telefone opcional e aceite contratual. Recursos internos descritos a partir da oferta oficial. |
| [Oculara](oculara/analise.md) | 7 | 4 | 11 | Histórico de ativação. O passo 4 pede telefone com DDD. |
| [Vizum](vizum/analise.md) | 7 | 3 | 24 | Histórico de ativação. Os planos testados pedem checkout com cartão. |
| [SSÓtica](ssotica/analise.md) | 1 | 183 | 6 no cadastro público, campos internos agrupados por estado | Avaliação autenticada em 02/12/2026. O.S., venda, caixa, crediário, compra, estoque e inventário testados. |

As quatro fichas novas somam **181 telas ou estados internos**, **12 telas públicas** e **848 ocorrências de campos e controles nas tabelas**. Os destinos descritos por fornecedores e os campos condicionados a configurações ou dados que ficaram indisponíveis constam nas pendências específicas de cada ficha.

A SSÓtica foi incorporada na conferência de 02/12/2026. Seu inventário agrupa os campos por estado e mantém a evidência dos fluxos executados na ficha do sistema. [Inventário da SSÓtica](ssotica/inventario.md) · [Comparação com o Tonni Óticas](ssotica/comparativo-tonni.md).

## Fluxos combinados e evidência

| Fluxo | Pré-requisito | Comportamento observado ou documentado | Referência |
|---|---|---|---|
| Cliente → receita → ordem de serviço | Selecionar cliente e receita existente ou nova | LinceIA reaproveitou a receita na ordem. O formulário liberou as opções de receita depois da seleção do cliente. | [LinceIA · cenário executado](linceia/analise.md#funções-e-fluxos-combinados) |
| Aro e ponte → medidas → ordem | Medidas de armação e diagonal aceitáveis | LinceIA calculou aro + ponte. Diagonal inferior ao aro bloqueou o salvamento. Be-Focus expõe ponte, largura, haste, altura, DP e medidas de montagem em blocos próprios. | [LinceIA · cenário executado](linceia/analise.md#funções-e-fluxos-combinados) · [Be-Focus · medidas](be-focus/analise.md#s-13) |
| Grau, tipo de lente e tratamento → preço | Grau, lente, tratamento e custos preenchidos | Fragasoft recalculou lentes, total e margem para multifocal com tratamento combinado. A validade do PDF vem de configuração. | [Fragasoft · Preço da Lente](fragasoft/analise.md#s-02) |
| Cliente, receita e profissional → conclusão | Cliente ativo, tipo de exame habilitado e profissional configurado | Be-Focus mostrou refração, confirmação de identidade/licença/assinatura e retorno. Os exames de óculos, contato, binocular e saúde ocular foram abertos. A documentação da tela indica bloqueio após conclusão e registro de emendas. | [Be-Focus · conclusão](be-focus/analise.md#s-14) · [Cadastro de profissional](be-focus/analise.md#s-46) |
| Faixa de grau e atributos → item de lente | Marca, tipo, índice, desenho, tratamento, faixa de grau e combinação com preço | Brnamgy exibiu seleção de olho e distância, recuperação de faixa pelo exame e aviso quando a combinação ainda carece de preço. | [Brnamgy · item de lente](brnamgy/analise.md#s-06) |
| Venda no balcão → entrega ou laboratório | Filial, cliente, vendedor, itens e operador de caixa | Brnamgy mostrou pagamento integral para carrinho só de produto. Um recibo de laboratório com armação e lente mostrou receita, pagamento inicial, prazo e saldo. | [Brnamgy · balcão](brnamgy/analise.md#s-07) · [Recibo](brnamgy/analise.md#s-72) |
| OS → reserva → venda → saldo | Produto com estoque, quantidade e avanço da OS | LinceIA confirmou passagem de cinco unidades físicas para três disponíveis e duas reservadas, seguida da baixa física de duas na venda. | [LinceIA · cenário executado](linceia/analise.md#funções-e-fluxos-combinados) |
| Recebimento → confirmação → estoque e histórico | Produto e quantidade, com fornecedor opcional na demo | Be-Focus apresentou sucesso para duas unidades. Saldo e histórico não refletiram a operação na leitura subsequente. Brnamgy expõe valorização, contagem, movimentos, transferências e documentos por fornecedor. | [Be-Focus · confirmação](be-focus/analise.md#s-50) · [Brnamgy · inventário](brnamgy/analise.md#s-40) |
| Laboratório → andamento → garantia e revisão | Cliente, pedido, laboratório e datas | Fragasoft tem etapas de andamento técnico, cadastro de retirada e garantia com retorno. A atualização automática entre módulos ficou pendente. | [Fragasoft · funções e fluxos](fragasoft/analise.md#funções-e-fluxos-combinados) |
| Venda ou OS → cobrança → baixa | Valores, cliente, vencimento e meio | LinceIA mostrou títulos em crediário e baixa parcial. Brnamgy distingue adiantamento de recebimento na entrega. Fragasoft expõe Pix, régua e fechamento. | [LinceIA](linceia/analise.md#funções-e-fluxos-combinados) · [Brnamgy](brnamgy/analise.md#funções-e-fluxos-combinados) · [Fragasoft](fragasoft/analise.md#funções-e-fluxos-combinados) |
| Assistência → peças → documento | Cliente e caso de reparo ou garantia | Be-Focus apresentou abertura do caso, inclusão de item e opção de cobrar imediatamente, ligada à emissão de documento. | [Be-Focus · atendimento](be-focus/analise.md#s-17) |
| Fiscal ou comunicação → configuração → execução | Emitente, homologação e certificado, ou canal de comunicação e autorização | A configuração NFS-e Nacional foi aberta na Fragasoft. Be-Focus mostrou conectores de contabilidade e pagamento. A execução externa ficou pendente. | [Fragasoft · configuração fiscal](fragasoft/analise.md#s-52) · [Be-Focus · integrações](be-focus/analise.md#s-47) |
| O.S. → reserva → venda → caixa | Cliente, receita, produto ativo e forma de pagamento | A SSÓtica mostrou duas unidades em O.S. e três em estoque. A venda desfez a reserva, registrou R$ 200 no caixa e marcou a O.S. vendida e entregue no histórico. | [SSÓtica · fluxos executados](ssotica/analise.md#funções-e-fluxos-combinados) |
| Compra → estoque → conta a pagar → inventário | Fornecedor, totais, itens e título do pedido | A SSÓtica exigiu lançamentos separados de estoque e contas a pagar. Foram confirmados seis itens, o título de R$ 150 e uma contagem sem divergência. | [SSÓtica · estoque](ssotica/inventario.md#estoque-compras-e-inventário) |
| Crediário → baixa parcial → próxima parcela | Parcelamento e seleção da destinação do saldo | Na SSÓtica, a baixa de R$ 30 deixou R$ 90 na parcela seguinte e abriu o comprovante. | [SSÓtica · financeiro](ssotica/inventario.md#financeiro-e-documentos-fiscais) |
