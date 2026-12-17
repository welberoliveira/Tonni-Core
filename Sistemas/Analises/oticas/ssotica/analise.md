# SSÓtica

## Acesso e escopo

- **Categoria** · Óticas.
- **Conferência** · 02/12/2026.
- **Modalidade** · Avaliação ativa. O painel mostrava sete dias restantes na primeira abertura.
- **Acesso observado** · Sessão autenticada em loja de avaliação, com acesso aos menus de vendas, compras, cadastros, estoque, marketing, financeiro, fiscal e relatórios.
- **Perfil confirmado** · Conta de avaliação com acesso de configuração da loja. Perfis adicionais e separação entre filiais foram observados nas telas de configuração.
- **Inventário** · [Telas, estados, campos e recursos](inventario.md).
- **Comparação** · [Lacunas do Tonni Óticas frente à SSÓtica](comparativo-tonni.md).
- **Ambiente de teste** · Os cadastros e lançamentos abaixo foram criados na loja de avaliação para relacionar as telas e conferir os efeitos de cada etapa.

## Inventário de telas

Os rótulos e opções seguem a interface observada. A obrigatoriedade indicada vem do formulário público antes do envio.

<a id="p-01"></a>
### P-01 · Crie sua conta gratuita no ssOtica

**Caminho** · [Cadastro do teste](https://app.ssotica.com.br/sistema-de-gestao-para-oticas).

**Ações e controles visíveis** · Iniciar meu teste gratuito.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nome | texto | Obrigatório | Seu nome |
| Email | e-mail | Obrigatório | O formulário informa que será usado para acessar o sistema. |
| Senha | senha | Obrigatório | Senha ocultada no campo. Regras de tamanho e composição pendentes de verificação. |
| Nome da ótica | texto | Obrigatório | Nome da sua ótica |
| Telefone / Whatsapp | telefone | Sem indicação no formulário inicial | DDD + Número. Validação após o envio pendente. |
| Cargo | seleção | Sem indicação no formulário inicial | Sócio / Proprietário (inicial), Diretor / Presidente, Gerente, Técnico, Consultor, Vendedor, Estudante e Outro. |

## Funções e fluxos combinados

**Evidência.** Executado indica que a gravação ou o efeito foi conferido em uma tela posterior. Observado indica que a tela, o comando ou a configuração foi aberto. Uma previsão de valores fica identificada como prévia até o lançamento correspondente.

| Fluxo | Pré-requisitos e passos | Resultado verificado |
|---|---|---|
| Ativação → painel | Completar o cadastro de teste e abrir o aplicativo. | Sessão autenticada e painel de avaliação observados. A etapa entre o envio e a ativação foi concluída pelo usuário. [Painel](inventario.md#s-01) |
| Produto → filial → preço e disponibilidade | Novo Produto → informar referência, preencher nome, unidade, grupo e grife → ativar a loja → custo, preço e saldo → salvar. | Com a grife vazia, o sistema bloqueou a gravação. Após selecionar uma grife, a armação apareceu no catálogo com cinco unidades. Custo R$ 40 e preço R$ 100 produziram lucro de R$ 60 e 150% sobre o custo. [Produtos](inventario.md#produtos-e-promoções) |
| Cliente → receita → O.S. | Nome do cliente → cadastrar receita na ficha → preencher grade → abrir nova O.S. → buscar cliente → escolher receita anterior. | O cadastro aceitou o cliente só com o nome na configuração da loja testada. A ficha contou uma receita. Ela apareceu na O.S. com a data de registro e a validade cadastrada. [Clientes](inventario.md#clientes-e-receitas) · [O.S.](inventario.md#ordens-de-serviço) |
| Medidas → cálculo → histórico da O.S. | Informar aro 52, ponte 18 e maior diagonal 57 → salvar → incluir ocorrência pela linha da O.S. | Aro + ponte foi calculado em 70 e exibido em campo bloqueado para edição. A O.S. abriu a prévia de impressão e a ocorrência gravada reapareceu no histórico da edição. [O.S.](inventario.md#ordens-de-serviço) |
| O.S. → reserva → venda → caixa | Incluir duas unidades na O.S. de R$ 200 → Vender → conferir cliente e item importados → adicionar Dinheiro, R$ 200 → Receber → Salvar. | Cinco unidades no catálogo antes da O.S. Após a O.S., a posição exibiu **Em OS 2** e **Est. Atual 3**. Após a venda, **Em OS 0**, **Est. Atual 3** e **Vendas Período 2**. A ficha do cliente passou a mostrar a O.S. como **Entregue** e **Vendida**. O caixa registrou entrada de R$ 200 e a venda ofereceu prévia dos documentos. [Vendas](inventario.md#vendas-e-pós-venda) · [Estoque](inventario.md#estoque-compras-e-inventário) · [Caixa](inventario.md#financeiro-e-documentos-fiscais) |
| Venda → pós-venda | Na linha da venda, escolher Gerar Pós-Venda. Conferir a ação substituta e abrir Venda Mais → Pós-Venda. | A linha passou a exibir Ver Pós-Venda. A primeira etapa do quadro mostrou uma tarefa futura. A configuração oferece criação manual ou automática, base na venda ou entrega e escolha de responsável. [Pós-Venda](inventario.md#vendas-e-pós-venda) |
| Orçamento → validação do contato | Novo Orçamento → vincular cliente → incluir produto e conferir total → Salvar. | A armação foi incluída com o preço de R$ 100. O sistema exigiu telefone de contato para avançar. A gravação e a conversão do orçamento ficaram pendentes. [Orçamentos](inventario.md#orçamentos) |
| Conta a receber → parcelas → baixa parcial | Criar título de R$ 120 em duas parcelas mensais → abrir baixa da primeira → registrar R$ 30 em dinheiro → adicionar diferença à próxima parcela → salvar. | O filtro inicial mostrou somente a primeira parcela de R$ 60. Sem filtro de período, apareceram as duas. A baixa mostrou diferença de R$ 30, recalculou a segunda parcela para R$ 90, abriu a prévia do comprovante e deixou uma parcela de R$ 90 em aberto no crediário do cliente. A interface oferece também nova parcela e distribuição do saldo. [Contas a receber](inventario.md#financeiro-e-documentos-fiscais) |
| Fornecedor → compra → estoque → contas a pagar | Selecionar fornecedor padrão → informar dados do documento e incluir três unidades a R$ 150 → informar título em parcela única → salvar → Lançar estoque → Lançar Contas a Pagar. | A gravação rejeitou total de itens 0 para uma linha incluída. Com os totais corrigidos, a compra foi gravada como Pedido. Os dois lançamentos exigiram confirmações separadas. Depois, a posição exibiu seis unidades, custo unitário R$ 50, duas vendidas e três compradas no período. O contas a pagar exibiu R$ 150 em aberto. [Entrada de Produtos](inventario.md#estoque-compras-e-inventário) · [Contas a pagar](inventario.md#financeiro-e-documentos-fiscais) |
| Estoque → seleção do universo → contagem → conferência → atualização | Filtrar o produto em Novo Inventário → identificar a contagem → contar seis unidades → Conferir Contagem → Concluir e atualizar estoque. | A conferência mostrou um produto com estoque e contagem iguais. O sistema confirmou a conclusão. O resumo final apresentou seis unidades e estoque avaliado em R$ 300. [Inventário](inventario.md#estoque-compras-e-inventário) |
| Campanha → público → previsão → mensagem | Empresa ou rede → filtro opcional → recalcular público → Avançar → escolher mensagem e momento. | A previsão mostrou zero clientes com telefone elegível. Com um filtro incompleto, o sistema exigiu o critério. Sem o filtro incompleto, o avanço criou rascunho. A etapa seguinte exibe Agora ou Agendar, data, hora e criação ou seleção do modelo. [Marketing](inventario.md#marketing) |

### Dependências e estados observados

| Processo | Cadeia de dependências | Limite da evidência |
|---|---|---|
| Venda direta, desconto e pagamento | Empresa e funcionário → item disponível para a empresa → cliente → forma de pagamento → valor recebido → comprovante e movimento. | Venda originada da O.S. executada. Campos de desconto, acréscimo, parcelamento, vencimento, autorização e cashback observados. Reversão, divisão em meios, cartão e cheque ficaram em leitura. |
| Lentes, receita e laboratório | Grupo e tipo de lente → grade de dioptrias e medidas → receita por olho → O.S. → laboratório ou montagem na loja. Configurações por tipo de O.S. e empresa afetam campos obrigatórios, fases e vias. | Receita e O.S. executadas. Grade multifocal, monofocal e de contato observadas. Leitura automática de arquivo e pedido externo de laboratório ficaram em leitura. |
| Fiscal | Emitente, contador, certificado, ambiente, série e numeração → NCM, CEST, CFOP e ICMS do grupo ou produto → tipo de nota → emitir e acompanhar status. | Configurações, opções de nota, inutilização e listas de status observadas. A emissão e a inutilização ficaram sem teste operacional. |
| Cobrança e conciliação | Empresa → conta ou convênio de cobrança → título ou cartões → remessa, retorno, antecipação ou conciliação. | Retornos exige cobrança bancária selecionada para importar arquivo. A lista de cartões cruza venda, O.S. e baixa. Integração bancária e movimentação externa ficaram sem teste operacional. |
| Integração Zeiss | Fornecedor e integração ativa → pedido faturado → parâmetros de boleto no contas a pagar → acompanhamento no Pagamento de Pedidos. | Acesso a Pedidos Faturados direcionou à configuração. A fila de pagamento expõe aguardando fechamento, aguardando pagamento e pago. A integração permaneceu em leitura. |
| Importação e rastreabilidade | Escolher modelo ou arquivo → importar clientes, produtos, compras ou contas → verificar histórico e retenção. | A tela de produtos informa download por 12 meses. XML é aceito na entrada de compras. Contas a pagar informa Excel, LibreOffice Calc, CSV e XML. A execução com arquivos ficou pendente. |
| Comissões e metas | Funcionário, forma de pagamento ou grupo → percentual e data-base → equipe/gerente quando aplicável → relatório. Meta de loja e de funcionário alimenta evolução. | Parâmetros e destinos observados. O relatório geral encaminhou à parametrização inicial. A fila de Atendimentos informou o PIN do vendedor como pré-requisito. |
| Troca e retorno ao estoque | Venda → Iniciar troca → itens e crédito → acompanhamento por utilização. | A lista da venda oferece o início da troca. O relatório de produtos vendidos informa que o item devolvido retorna ao estoque e sai do relatório. O efeito ficou sem confirmação em registro de teste. |
| Permissões e documentos por filial | Empresa → modelo ou grupo de permissões → usuário e lojas → permissões por área. Configuração da loja alimenta vias de O.S., termo de garantia e declaração de dívida. | Formulários observados. Criação de usuários, convites e alteração de permissões ficaram em leitura. |

## Limites da conferência

- O cadastro e as rotinas essenciais foram observados no ambiente de avaliação de uma empresa. A experiência com múltiplas filiais, perfis adicionais e módulos dependentes de contratação ainda precisa de verificação.
- **Configuração DRE** abriu um formulário incorporado de contato para o Painel Estratégico. O demonstrativo estratégico interno não ficou disponível. **Resultado** e **Fluxo Financeiro** foram acessados separadamente pelo menu Financeiro.
- Os testes criaram registros fictícios de cliente, receita, produto, O.S., venda, pós-venda, crediário, compra, inventário e campanha em rascunho na loja de avaliação. Envio de mensagens, emissão fiscal e integração bancária ficaram em leitura.
- A navegação foi concluída no painel. A interrupção do controle remoto ocorreu durante o salvamento da extração tabular, após a coleta. O inventário registra os rótulos e estados recuperados das telas observadas e identifica os pontos com detalhe pendente.
