# Inventário funcional da SSÓtica

Conferência de 02/12/2026 na loja de avaliação. Cada identificador representa uma tela ou estado específico. As rotas com loja ou registro são descritas pelo caminho no menu. Campos agrupados pela função conservam as distinções por olho, período, operação, preço e filial. “Obrigatório” identifica uma marca visível ou uma validação exercitada. [Escopo e fluxos executados](analise.md).

## Painel e navegação

| ID | Tela ou estado | Campos, indicadores e controles | Funções e dependências |
|---|---|---|---|
| <a id="s-01"></a>S-01 | Painel de Informações | Vendas acumuladas, total do mês anterior, períodos atual e anterior, percentual e referência de meta, contas a pagar e a receber em aberto, situação do contas a receber, aniversariantes da semana, pós-vendas do dia, receitas vencidas, O.S. a entregar, produtos vencidos e a vencer, produtos abaixo do estoque mínimo. | Comparar mês anterior, mesmo mês do ano anterior e últimos 12 meses. Abrir situações do contas a receber e listagem de produtos por validade. |
| <a id="s-02"></a>S-02 | Cabeçalho e menu | Empresa ativa, indicador de dias da avaliação, notificações, perfil, menu lateral, aviso de política de senha e atalho de suporte remoto. | Navegar pelos módulos, abrir a empresa ativa, alternar a largura do menu, abrir ajuda e chat ou sair. |
| <a id="s-03"></a>S-03 | Central de Ajuda | Busca, base de conhecimento, perguntas frequentes, requisitos, parcerias, vídeos, materiais gratuitos e novidades. | Acesso a conteúdo oficial a partir da sessão. |
| <a id="s-04"></a>S-04 | Ganhe uma Mensalidade | Formulário incorporado. Nome do colaborador responsável e CNPJ da loja nas perguntas iniciais. | Avançar e voltar no questionário. A indicação ficou em leitura. |

## Clientes e receitas

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-05"></a>S-05 | Clientes → lista, busca e exportação | Busca, situação de atividade, período, cidade, opção de filtro e termo de busca. Novo Cliente, Importar Clientes, Buscar, Exportar Clientes e Exportar Receitas. Resumo na linha com loja de cadastro, data e contadores de venda, O.S., receita e crediário. |
| <a id="s-06"></a>S-06 | Clientes → Importar Clientes | Controle de importação e baixar planilha modelo. |
| <a id="s-07"></a>S-07 | Novo Cliente → pessoa física | Tipo de pessoa, cadastrado em, nome, apelido, CPF, RG, data de nascimento, inscrição estadual, inscrição municipal, Suframa. CEP, cidade, bairro, endereço, número e complemento. Nome do pai, nome da mãe, responsável e grau de parentesco. Profissão, origem do cliente, código externo, acréscimo/desconto padrão, sexo, renda familiar, escolaridade, vendedor de preferência e observação. |
| <a id="s-08"></a>S-08 | Novo Cliente → pessoa jurídica | Tipo, cadastrado em, razão social, fantasia, CNPJ, responsável legal, inscrições estadual e municipal, Suframa e o bloco de endereço. A troca de tipo muda os rótulos e os campos de identificação. |
| <a id="s-09"></a>S-09 | Novo Cliente → Novo Telefone | Identificação, DDI, número, principal, habilitar SMS, habilitar WhatsApp e permitir contato por telefone. A opção SMS apareceu bloqueada no estado inicial observado. |
| <a id="s-10"></a>S-10 | Novo Cliente → Novo E-mail | Identificação, endereço de e-mail, principal e permitir contato por e-mail. |
| <a id="s-11"></a>S-11 | Novo Cliente → Nova Referência | Linha adicionável para referência de contato. As opções específicas de preenchimento dessa linha ficaram pendentes. |
| <a id="s-12"></a>S-12 | Cadastro de cliente → limite de crédito | Aplicar mesmo valor de limite, limite de crédito por loja, valor em aberto, disponível e situação do crédito. A ação Aplicar propaga o valor comum aos registros da grade. |
| <a id="s-13"></a>S-13 | Ficha do cliente | Dados pessoais e comerciais, loja de cadastro, tempo como cliente, renda, situação, saldo cashback, histórico e contadores por aba. Capturar foto, alterar, cadastrar receita, iniciar venda, abrir O.S., apagar e anonimizar. |
| <a id="s-14"></a>S-14 | Ficha → Vendas | Histórico e total da venda associada. A ficha abriu com texto de nenhuma compra no estado vazio e com contador após a venda. |
| <a id="s-15"></a>S-15 | Ficha → Trocas | Histórico de trocas do cliente e estado vazio. |
| <a id="s-16"></a>S-16 | Ficha → O.S. | Contagem, valor total, número da O.S., valor e estados de entrega e venda. |
| <a id="s-17"></a>S-17 | Ficha → Receitas | Quantidade, receita, situação de validade e data de validade. |
| <a id="s-18"></a>S-18 | Ficha → Crediário | Total de crediário, parcelas abertas, montante aberto, montante vencido e título. Abriu com saldo R$ 90 após a baixa parcial. |
| <a id="s-19"></a>S-19 | Ficha → Renegociações | Histórico de renegociações e estado vazio. |
| <a id="s-20"></a>S-20 | Ficha → Cheques | Histórico de cheques do cliente e estado vazio. |
| <a id="s-21"></a>S-21 | Ficha → Marketing | Histórico de comunicações e estado vazio. |
| <a id="s-22"></a>S-22 | Ficha → Arquivos anexados | Área de anexos e QR Code de integração móvel. |
| <a id="s-23"></a>S-23 | Ficha → Alterar | Reabre a identificação pessoal ou jurídica, endereço, contatos, dados comerciais, limite e observação. |
| <a id="s-24"></a>S-24 | Ficha → Cadastrar Receita | Médico/optometrista, receita válida até, esférico, cilíndrico, eixo, DNP, altura em longe OD, longe OE, perto OD e perto OE. Adição, imagem da receita, QR Code, voltar e salvar. A grade tem 20 células de medida mais a adição. |

## Produtos e promoções

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-25"></a>S-25 | Produtos → lista e filtros | Busca por descrição, referência, código de barras, grupo, grife ou fornecedor, situação de arquivamento, grupo, subgrupo, grife, fornecedor, período e ordenação por referência ou descrição. Novo Produto, Baixar Planilhas Modelos, Importar Planilhas, Histórico de Importações e três exportações, completa, preço e estoque, e dados do produto. |
| <a id="s-26"></a>S-26 | Novo Produto → referência | Referência, Continuar e Cancelar. Referência vazia gera numeração automática. Uma referência existente abre o cadastro para edição. |
| <a id="s-27"></a>S-27 | Produto → dados principais | Nome, referência, GTIN/EAN-13, unidade, grupo, subgrupo, grife, fornecedores, venda somente com O.S. e controlar estoque. Unidade lista FR, KIT, PAR, PC e UN. Grife exigida na gravação testada. |
| <a id="s-28"></a>S-28 | Produto → características adicionais | Cor, tamanho, formato, gênero, tipo de lente. Gênero feminino, masculino ou unissex. Tipo monofocal, bifocal, multifocal, ocupacional ou lente de contato. |
| <a id="s-29"></a>S-29 | Produto → lente oftálmica multifocal | Índice de refração 1.50, 1.53, 1.56, 1.59, 1.60, 1.67 e 1.74. Grade com esférico mínimo/máximo, cilíndrico mínimo/máximo, soma máxima Esf + Cil, adição mínima/máxima e prisma mínimo/máximo. Indicações O.S. nos critérios vinculados. |
| <a id="s-30"></a>S-30 | Produto → lente monofocal e lente de contato | Monofocal apresentou diâmetro de lente com opções positiva e negativa e retirou adição da parte observada da grade. Contato apresentou curva base BC e diâmetro DIA, além dos campos de grau. |
| <a id="s-31"></a>S-31 | Produto → preço e estoque por empresa | Ativação por empresa, validade, localização, custo, percentual de lucro, lucro em reais, venda, quantidade atual e mínima. A edição exibe o preço e o estoque de cada loja. |
| <a id="s-32"></a>S-32 | Produto → imagens, observação e vitrine | Cinco posições de imagem, visualização, recorte, impressão e exclusão de imagem, QR Code, observação, editor de descrição, lente, ponte, haste, material, modelo e publicação por empresa. Materiais incluem acetato, metal, titânio, alumínio, aço inox, madeira, injetados, silicone e nylon. |
| <a id="s-33"></a>S-33 | Produto → informações fiscais expandidas | NCM, CEST e operações dentro e fora do estado com CFOP de venda, devolução de compra, remessa em garantia e transferência. Configuração vinculada ao produto ou grupo, com emissão de NF-e/NFC-e em módulo próprio. |
| <a id="s-34"></a>S-34 | Produtos → histórico de importação/exportação | Empresa, planilha, usuário, situação, tipo da data, período, busca, abas de importações e exportações. Disponibilidade de download por 12 meses informada na tela. |
| <a id="s-35"></a>S-35 | Promoções → lista | Empresa, busca, status, tipo de período, período, Nova Promoção e Buscar. |
| <a id="s-36"></a>S-36 | Nova Promoção | Nome, empresa, data de início e fim, descrição, vincular todos os clientes, importar clientes, tipo de promoção, aplicar o mesmo desconto, busca de produto e leitor. Tipos percentual de desconto, valor de desconto e preço final. |
| <a id="s-37"></a>S-37 | Promoções → Filtrar Produtos | Grupo, subgrupo, grife ou fornecedor, incluir todos, voltar e cancelar. Depende das tabelas de produto. |

## Orçamentos

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-38"></a>S-38 | Orçamentos → lista | Filtros de pesquisa, funcionário, Buscar e Novo Orçamento. |
| <a id="s-39"></a>S-39 | Novo Orçamento → dados principais | Empresa, funcionário, data do registro, data de validade, vincular cadastro de cliente Sim/Não e observação. Quando vinculado, busca por nome, apelido, CPF ou RG, DDI e telefone. |
| <a id="s-40"></a>S-40 | Orçamento → produtos e serviços | Leitor de código de barras, busca por nome/referência/código, quantidade e preço. A grade exibe tipo, referência, unidade, produto, validade, quantidade, valor unitário, ajuste, valor líquido, acréscimo/desconto e total. Desconto e acréscimo em percentual e em reais. Incluir, cancelar e salvar. |
| <a id="s-41"></a>S-41 | Orçamento → validação | Exigiu telefone de contato para gravar mesmo com cliente vinculado. O item, o preço e o valor total foram conferidos. A conversão ficou pendente. |

## Ordens de serviço

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-42"></a>S-42 | O.S. → lista | Empresa, tipo, período de registro ou outro evento, situação de entrega, adiantamento total/parcial/sem adiantamento, filtros avançados, filtro simples, limpar e buscar. Resumo por laboratório e médico/optometrista. Com registro aparecem relatório, exportação, gerar venda, entregar ou imprimir em lote. |
| <a id="s-43"></a>S-43 | Nova O.S. → dados principais | Empresa, tipo de O.S., data/hora do registro, funcionário, número bloqueado, busca de cliente, data/hora prometida de entrega, origem e observação. A escolha do cliente abre resumo e receitas existentes. |
| <a id="s-44"></a>S-44 | O.S. → receita nova ou existente | Abas das receitas recentes e Nova Receita. Médico/optometrista, validade, esférico, cilíndrico, eixo, DNP, altura nas quatro posições longe/perto e OD/OE, adição. Nova receita, modal de regras, limpar dados, QR Code, anexar imagem/PDF, apenas anexar e enviar para preencher por IA. |
| <a id="s-45"></a>S-45 | O.S. → produtos e serviços | Pesquisa por nome, referência ou código, leitor de código, cadastrar novo produto, quantidade, unitário e incluir item. Tipo, referência, unidade, produto ou serviço, quantidade, preço unitário, ajuste, unitário líquido, acréscimo/desconto e total na grade. Apagar item. |
| <a id="s-46"></a>S-46 | O.S. → adiantamento | Forma de pagamento, valor, data do lançamento no caixa, quantidade de parcelas, código de autorização, caixa/gaveta e Registrar. Parcelas e autorização aparecem bloqueadas no estado inicial. |
| <a id="s-47"></a>S-47 | O.S. → laboratório e lente | Laboratório, montagem em loja ou laboratório, possui receita, lente pronta ou surfaçada, materiais policarbonato/resina/Trivex, descrição, coloração, tratamentos, CRO, CVP, distância de leitura, olho dominante, corredor e seleção de desenho de 1 a 8. |
| <a id="s-48"></a>S-48 | O.S. → armação e medidas especiais | Tipo friso/fio de nylon, furo/parafuso, metal ou zilo/acetato. Aro, ponte, aro + ponte, maior diagonal, altura vertical, distância pupilar, longe OD/OE, perto OD/OE, cinco posições de gravação indelével, distância vértice, inclinação pantoscópica, Framefit, distância entre hastes, distância frontal, ângulo panorâmico, nascimento, área privilegiada e distância de visão. |
| <a id="s-49"></a>S-49 | O.S. → anexos e impressão | Anexar documento, salvar, imprimir e voltar. Prévia oferece as vias aplicáveis à O.S., à loja, ao cliente e ao laboratório segundo a configuração. |
| <a id="s-50"></a>S-50 | O.S. → ações e editar | Editar, Vender, Imprimir, Ocorrência e Opções. A edição reabre os dados de registro, cliente, receita, produtos, adiantamento, lentes, armação e documentos e mostra histórico de etapas. |
| <a id="s-51"></a>S-51 | O.S. → ocorrência | Diálogo “Incluir ocorrência?” com identificação da O.S., mensagem, confirmação e cancelamento. Após gravar, a mensagem reapareceu na edição. |

## Vendas e pós-venda

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-52"></a>S-52 | Vendas → lista | Empresa, No. Venda, período, funcionário, situação e busca simples/avançada. Resumo de número, tíquete médio, total bruto, desconto, acréscimo, crédito de trocas e total líquido. Imprimir, exportar, SMS, comprovante e gerar/ver pós-venda. |
| <a id="s-53"></a>S-53 | Venda → dados principais e importação | Empresa, funcionário, data, Importar Ordem de Serviço e observação. O atalho Vender na linha da O.S. trouxe a ordem, o cliente e os itens. |
| <a id="s-54"></a>S-54 | Venda → itens e totalização | Leitor, busca, cadastro rápido, quantidade, preço, grade de origem, tipo, referência, unidade, descrição, validade, quantidade, unitário, ajuste, líquido, acréscimo/desconto, total por linha, desconto e acréscimo financeiramente em percentual e reais, valor líquido e gerar cashback. |
| <a id="s-55"></a>S-55 | Venda → finalização e recebimento | Cliente, origem, forma de pagamento, valor, parcelas, primeiro vencimento, código de autorização, Receber, apagar pagamento lançado, valor recebido, restante, termo de garantia, salvar e voltar. Termo de garantia remete à configuração da empresa. |
| <a id="s-56"></a>S-56 | Venda → pós-gravação | Impressão de Documentos da Venda, Imprimir/Salvar e Fechar. Na linha da venda, Cancelar, Apagar, Iniciar troca e Duplicar. |
| <a id="s-57"></a>S-57 | Venda Mais → Atendimentos | Tela inicial explica fila e contagem de atendimentos ganhos/perdidos, motivos de perda e PIN individual do vendedor. Ir para cadastros. Operação da fila depende de PIN. |
| <a id="s-58"></a>S-58 | Venda Mais → Metas | Visão introdutória de metas da loja e do funcionário, previsão e gráfico de evolução. Ação Definir metas. O formulário de configuração ficou pendente de confirmação. |
| <a id="s-59"></a>S-59 | Venda Mais → Pós-Venda | Busca por cliente, número da venda ou O.S. Quadro com primeira, segunda e terceira etapas, tarefas do dia e futuras, configurações de etapa e exportação. |
| <a id="s-60"></a>S-60 | Pós-Venda → filtros e configuração | Funcionários, status no prazo/último dia/atrasados/apagadas/concluídos, data da venda e marcador. Criação automática/manual, referência na data de venda/entrega e responsável por tarefa. Importação de vendas com início, fim e seleção. |

## Marketing

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-61"></a>S-61 | Campanhas → lista | Empresa, filtro e busca, abas Agendadas, Enviando, Enviadas, Rascunhos e Canceladas. Rascunho oferece duplicar, excluir, editar filtros e configurações. |
| <a id="s-62"></a>S-62 | Campanha → público e previsão | Empresa, nome obrigatório, clientes ativos dessa empresa ou de toda a rede, contador de clientes e telefones, criar/remover filtro e atualizar previsão. |
| <a id="s-63"></a>S-63 | Campanha → filtros | Tipo Pós-venda, Financeiro ou Relacionamento. Em Relacionamento foram vistos aniversário entre datas, idade entre, cidade, bairro, renda entre valores e sexo. Critério obrigatório quando existe filtro. |
| <a id="s-64"></a>S-64 | Campanha → mensagem e agendamento | Agora ou Agendar, data, hora de 8h a 21h, escolher ou criar mensagem, voltar e salvar. A previsão com zero destinatários permitiu criar rascunho. A tela condiciona envio ou agendamento à escolha da mensagem. |
| <a id="s-65"></a>S-65 | Histórico de envio de SMS | Empresa, filtros e categorias Aniversário, Avulsa, Cobrança, Marketing, Ordem de Serviço, Receita Vencida e Venda. |
| <a id="s-66"></a>S-66 | Modelos de SMS → lista e novo | Categorias Aniversário, Cobrança, Ordem de Serviço, Venda e Receita Vencida. Novo modelo com tipo, identificação, corpo de até 120 caracteres e inclusão por empresa. |
| <a id="s-67"></a>S-67 | Eventos de SMS → lista e novo | Empresa, aplicar filtro e novo evento. Nome, status, todos os dias, hora de envio e mensagem do catálogo. Requer modelo e canal habilitado para automação. |

## Estoque, compras e inventário

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-68"></a>S-68 | Estoque → Acerto | Empresa e busca de produto. A tela parte da seleção da empresa e do item a ajustar. Detalhe de gravação ficou pendente. |
| <a id="s-69"></a>S-69 | Estoque → Posição Atual | Empresa, busca, grupos, subgrupos, grifes, fornecedores e período. Colunas de referência, unidade, produto, grife, grupo, subgrupo, fornecedores, em O.S., estoque atual e mínimo, custo, vendas e compras no período. |
| <a id="s-70"></a>S-70 | Entrada de Produtos → lista e importação | Empresa, busca, status Pedido/Compra/Concluída, tipo de período (lançamento, estoque ou pagamento), período. Novo Pedido, importação XML, configurar, imprimir, baixar XML e enviar ao contador. |
| <a id="s-71"></a>S-71 | Entrada → dados do pedido e fornecedor | Empresa, data, número do documento e observação. Busca do fornecedor por nome, referência ou cidade, novo fornecedor, razão social, CNPJ e endereço. |
| <a id="s-72"></a>S-72 | Entrada → dados da compra | Número de itens, quantidade total e valor total. Manter preço ou percentual de lucro; calcular por custo médio ou última compra; considerar estoque negativo como zero ou como saldo. O sistema valida a correspondência dos totais com as linhas. |
| <a id="s-73"></a>S-73 | Entrada → produto e conversão de unidade | Leitor, busca por nome/referência/código, quantidade da compra, custo total e embalagem. Após inclusão aparecem quantidade, custo unitário, quantidade e custo de venda, validade, estoque, custo, margem e venda em valores atuais e novos. |
| <a id="s-74"></a>S-74 | Entrada → pagamento vinculado | Informar dados de pagamento, plano de conta, tipo de documento, descrição do contas a pagar, parcela única ou várias, valor, emissão, mês de competência, vencimento, cobrança paga e anexar arquivo. |
| <a id="s-75"></a>S-75 | Entrada → efetivação e reversão | Editar e imprimir. Lançar estoque e Lançar Contas a Pagar abrem confirmações independentes. Após lançar, aparecem Desfazer lançamento, Gerar Etiquetas e Remover Contas A Pagar. A linha oferece Apagar antes dos lançamentos. |
| <a id="s-76"></a>S-76 | Estoque → Etiquetas por produto | Empresa, modelo, pesquisa por produto, ajuda e manual, dados de impressão e etiquetas utilizadas. Incluir item, total de itens e etiquetas, finalizar e gerar. A tela informa limite de 500 por geração. |
| <a id="s-77"></a>S-77 | Etiquetas → pesquisa por categorias e datas | Pesquisa por categorias, data de cadastro ou data de importação. Escolha do modelo, parâmetros de impressão e seleção de produtos. Uma compra lançada oferece Gerar Etiquetas diretamente. |
| <a id="s-78"></a>S-78 | Inventário → lista | Empresa, busca, filtro e período. Novo Inventário. |
| <a id="s-79"></a>S-79 | Inventário → seleção de produtos | Empresa, validade vencida/a vencer, período, busca, grupos, subgrupos, grifes, fornecedores, somente produtos com estoque positivo e identificação do inventário. Colunas referência, unidade, produto, grupo, subgrupo, grife, fornecedores e estoque. |
| <a id="s-80"></a>S-80 | Inventário → contagem | Descrição, contagem individual ou em lista, impressão da lista, leitor de código, busca de produto, quantidade, validade, incluir item e conferir. Grade com referência, produto, validade, contagem, estoque atual e diferença. |
| <a id="s-81"></a>S-81 | Inventário → conferência | Contadores de estoque negativo, igualdade, estoque maior e menor. Filtros por contado e não contado, e por diferença. Continuar contagem ou concluir e atualizar estoque. |
| <a id="s-82"></a>S-82 | Inventário → concluído | Identificação, valor do estoque, total de produtos e unidades. Grade de referência/produto, em O.S., estoque total, validade, custo unitário e total. |
| <a id="s-83"></a>S-83 | Estoque → Histórico Movimentação | Empresa, área de filtro e busca de movimentações. |
| <a id="s-84"></a>S-84 | Estoque → Zerar Estoque | Empresa, opções de filtro e Atualizar. Comando observado em leitura. |

## Financeiro e documentos fiscais

| ID | Tela ou estado | Campos, colunas e controles |
|---|---|---|
| <a id="s-85"></a>S-85 | Contas a Pagar → lista/importação | Empresa, busca, fornecedor, plano de conta, situação, tipo de período, período, tipo de documento, busca e limpar. Importa Excel, LibreOffice Calc, CSV e XML. Novo, relatório completo, exportar, ordenar, alterar, baixar, cancelar e apagar. |
| <a id="s-86"></a>S-86 | Contas a Pagar → parcela única | Empresa, fornecedor, plano de conta, tipo de documento, descrição, número, valor, emissão, mês de competência, vencimento, cobrança paga e arquivo. |
| <a id="s-87"></a>S-87 | Contas a Pagar → várias parcelas | Dados do título, quantidade, valor total, vencimento inicial e intervalo de repetição, com grade de parcelas. |
| <a id="s-88"></a>S-88 | Contas a Pagar → conta recorrente | Dados do título e modalidade de repetição recorrente. A associação exata entre os campos condicionais e suas opções ficou pendente. |
| <a id="s-89"></a>S-89 | Contas a Receber → lista | Empresa, nosso número, código de barras, modalidade da busca, termo, situação, tipo do período, datas e tipo de cobrança/documento. Busca por nome/apelido, CPF, RG, CNPJ, inscrição estadual, venda, documento ou código externo. Situações em aberto, pago, em atraso, cancelado ou renegociado. Novo, relatório, cobrança, alterar, baixar, renegociar e cancelar. |
| <a id="s-90"></a>S-90 | Contas a Receber → parcela única | Empresa, cliente, plano de conta, tipo de documento, tipo de cobrança, número, descrição, valor, vencimento e Recebido. |
| <a id="s-91"></a>S-91 | Contas a Receber → várias parcelas | Quantidade, valor total, vencimento da primeira parcela, intervalo mensal fixo ou repetição, frequência em dias/semanas/meses/anos, grade parcela, vencimento e valor. |
| <a id="s-92"></a>S-92 | Contas a Receber → baixa | Empresa, venda, parcela, vencimento, valor, multa/juros, valor a receber, desconto, acréscimo, empresa da baixa, data de recebimento e forma de pagamento. Valor, parcelas, código de autorização, Receber, apagar meio e salvar. |
| <a id="s-93"></a>S-93 | Contas a Receber → saldo da baixa parcial | Total dos meios, diferença, saldo restante e ações Incluir nova parcela, Adicionar diferença na próxima parcela ou Distribuir diferença entre as parcelas. Grade com parcela, vencimento, valor e recebimento. |
| <a id="s-94"></a>S-94 | Contas a Receber → comprovante | Prévia do comprovante após gravar a baixa. Fechar, salvar documento e imprimir. |
| <a id="s-95"></a>S-95 | Caixa → posição atual | Empresa, data, seleção do caixa, status, data e hora da abertura, movimentos, entradas, saídas e resumo por forma de pagamento. Imprimir, ajuste de saldo inicial, sangria, suprimento e fechar. |
| <a id="s-96"></a>S-96 | Caixa → ajuste de saldo | Saldo inicial, cancelar e confirmar. |
| <a id="s-97"></a>S-97 | Caixa → sangria | Pagamento de despesa ou transferência para outra conta. Categoria, fornecedor, histórico, mês de competência, valor pago e comprovante. Cancelar e confirmar. |
| <a id="s-98"></a>S-98 | Caixa → suprimento | Transferência ou nova entrada. Conta de origem, histórico e valor. Transferência contempla contas da empresa ou de outra empresa da rede. |
| <a id="s-99"></a>S-99 | Caixa → fechamento | Confirmação de fechamento para o caixa selecionado, com cancelar e confirmar. |
| <a id="s-100"></a>S-100 | Fluxo Financeiro | Empresas, tipo de período semana/mês/ano, mês, períodos com previsto, realizado e totais, categorias, receitas de vendas. |
| <a id="s-101"></a>S-101 | Resultado | Empresa, tipo de período semana/mês/ano, mês, lançamentos do período, exportar, imprimir resumido e detalhado. |
| <a id="s-102"></a>S-102 | Recebimentos Cartão | Empresa, situação antecipado/não antecipado, tipo de recebimento (vendas, O.S. ou baixa), tipo de data, datas do período e formas de pagamento crédito/débito. |
| <a id="s-103"></a>S-103 | Antecipações | Empresa, período e busca. Períodos incluem hoje, ontem, esta semana, este mês, próximos períodos e até o fim do mês/ano. |
| <a id="s-104"></a>S-104 | Cobrança Bancária → Remessas | Empresa, cobrança bancária e lista de arquivos gerados. |
| <a id="s-105"></a>S-105 | Cobrança Bancária → Retornos | Empresa, cobrança bancária e importação de arquivo após selecionar a cobrança. |
| <a id="s-106"></a>S-106 | Pedidos Faturados → Zeiss | Na empresa sem integração operacional, abriu a configuração Zeiss. Empresa, fornecedor, ativar integração e parâmetros para lançar boleto no contas a pagar. |
| <a id="s-107"></a>S-107 | Pagamento Pedidos → Zeiss | Empresa, paciente, número, situação, período, limpar e buscar. Status aguardando fechamento, aguardando pagamento e pago. |
| <a id="s-108"></a>S-108 | Cheques | Empresa, tipo do período emissão ou depósito, período e busca. |
| <a id="s-109"></a>S-109 | Renegociações | Empresa, status ativo/cancelado, período e busca. |
| <a id="s-110"></a>S-110 | Trocas | Empresa, situação do crédito, tipo do período e busca. Situações utilizado, não utilizado, inutilizado ou apagado. Data de troca ou utilização. |
| <a id="s-111"></a>S-111 | Contas | Empresa, nova conta, lista e ações, consulta lateral, editar e excluir. |
| <a id="s-112"></a>S-112 | Documentos Fiscais → lista | Empresa, tipo de documento NF-e/NFC-e/CF-e SAT, tipo de nota, número fiscal, venda ou O.S., data e busca. Tipos venda, devolução, remessa em garantia, importação e outros. |
| <a id="s-113"></a>S-113 | Documentos Fiscais → estados | Emitidos, Rascunhos, Contingência Offline/Rejeitadas, Falha de Comunicação, Em Processamento, Cancelados, Denegados e Resultado Busca. Alguns estados exibem filtros adicionais de período. |
| <a id="s-114"></a>S-114 | Documentos Fiscais → Nova Nota | Menu de devolução manual ou por XML, remessa em garantia manual ou por XML, venda, importação e outros tipos. |
| <a id="s-115"></a>S-115 | Documentos Fiscais → inutilização | Escolher nota fiscal do consumidor (NFC-e) ou nota fiscal (NF-e), voltar e Inutilizar Notas. A etapa de envio não foi exercitada. |

## Relatórios

Os controles de busca, impressão ou exportação abaixo correspondem a cada página. O [Histórico de Importações/Exportações](#s-34) também aparece neste menu.

| ID | Tela | Campos, agrupamentos e controles |
|---|---|---|
| <a id="s-116"></a>S-116 | Produtos Vendidos | Empresa, abrangência dos produtos, parâmetros de período, grupos, consulta, ordenação e buscar. Períodos rápidos, como ontem, 7 ou 30 dias, meses atual/anterior e outro período. A tela informa que itens devolvidos em troca ficam fora do relatório. |
| <a id="s-117"></a>S-117 | Produtos Sem Giro | Empresa, quantidade de dias sem giro, grupos, filtros de produto, busca e ordenação por descrição. |
| <a id="s-118"></a>S-118 | Receitas Vencidas | Empresa, ocultar clientes com novas receitas, buscar e período rápido, de mês anterior a próximo mês, ou intervalo escolhido. |
| <a id="s-119"></a>S-119 | Aniversários | Empresa e período rápido ou data escolhida. |
| <a id="s-120"></a>S-120 | Vendas | Empresa, funcionários, formas de pagamento, agrupamento, período e busca. |
| <a id="s-121"></a>S-121 | Extrato Financeiro | Empresa, contas, período rápido ou intervalo e busca. |
| <a id="s-122"></a>S-122 | Posição Atual do Estoque | Empresa, grupos, demais filtros do catálogo, Buscar, Imprimir Relatório e Exportar Relatório. |
| <a id="s-123"></a>S-123 | Caixas | Empresa, modelo, período e caixa. Resumo diário, diário detalhado, consolidado por data e consolidado por forma de pagamento. Buscar e imprimir. |
| <a id="s-124"></a>S-124 | Contas a Pagar | Empresa, situação, tipo de período, documento, intervalo, ordenação, limpar e buscar. |
| <a id="s-125"></a>S-125 | Contas a Receber | Empresa, status, tipo de período, tipo de cobrança, intervalo, ordenação, limpar e buscar. |
| <a id="s-126"></a>S-126 | Livro de Receitas | Empresa, evento usado para datas (registro, previsão, venda, entrega, perda ou cancelamento), período e imprimir. |
| <a id="s-127"></a>S-127 | Comissões | Na empresa testada, redirecionou a Parâmetro de Comissão. Consultar [Gestão de comissões](#gestão-de-comissões-e-cadastros). |
| <a id="s-128"></a>S-128 | Comissões por Gerente/Equipe | Empresa, gerente/equipe, período e busca. |
| <a id="s-129"></a>S-129 | Validade de produtos | Empresa, grupos, critério de validade, período, busca de vencidos ou dos próximos 30, 60 ou 90 dias. |

## Gestão de comissões e cadastros

| ID | Tela ou estado | Campos e recursos |
|---|---|---|
| <a id="s-130"></a>S-130 | Configuração Gerente/Equipe | Empresa e quadro de equipes. Destino para vincular gerente aos funcionários antes do cálculo. Cadastro e apuração ficaram em leitura. |
| <a id="s-131"></a>S-131 | Parâmetro de Comissão | Empresa, configuração por funcionário, forma de pagamento ou funcionário e grupo, data-base do cálculo e salvar. |
| <a id="s-132"></a>S-132 | Parâmetro por Gerente/Equipe | Empresa, gerente/equipe, critério de data da venda e salvar. |
| <a id="s-133"></a>S-133 | Convênios → lista e novo | Busca, novo, formulário de convênio, voltar e salvar. |
| <a id="s-134"></a>S-134 | Contas → nova conta | Dados principais e informações bancárias. Nova Conta, ações por conta, voltar e salvar. A empresa contextualiza a conta. |
| <a id="s-135"></a>S-135 | Formas Pagamento → lista e nova | Empresa, busca, nova, simular pagamento, configuração ao finalizar venda e configuração da NFC-e. Formas iniciais incluíam carnê, cartões de crédito/débito, cheque e dinheiro. |
| <a id="s-136"></a>S-136 | Grifes → lista e nova | Busca, nome da grife, contador de vínculo em lista, voltar e salvar. |
| <a id="s-137"></a>S-137 | Médico / Optometrista → lista e novo | Busca de profissional, dados principais, bloco de endereço, voltar e salvar. Relaciona-se à receita, à O.S. e aos relatórios. |
| <a id="s-138"></a>S-138 | Responsáveis Técnicos → lista e novo | Empresa, busca, inclusão de responsável técnico, voltar e salvar. |
| <a id="s-139"></a>S-139 | Grupos de Produtos → lista e novo | Busca, cadastro por grupo, aba Produto e Config. Fiscais. NCM primeiro, CEST por código ou descrição, nova configuração fiscal, CFOP de entrada/saída, ICMS e ICMS substituição tributária dentro e fora do estado. |
| <a id="s-140"></a>S-140 | Subgrupos de Produtos → lista e novo | Busca, cadastro de nome do subgrupo, voltar e salvar. |
| <a id="s-141"></a>S-141 | Plano de Contas → lista e nova conta | Busca, hierarquia de categorias e conta pai, com opção sem conta pai. Voltar e salvar. Categorias alimentam venda, compra, baixas, caixa e resultado. |
| <a id="s-142"></a>S-142 | Configuração DRE | Formulário incorporado do Painel Estratégico. Perguntas iniciais de nome e e-mail, anterior, próxima e OK. O acesso ao demonstrativo ficou condicionado a essa etapa. |
| <a id="s-143"></a>S-143 | Configurações Fiscais (Produto) → lista e nova | CFOP entrada e saída, ICMS e ICMS substituição tributária. Dentro e fora do estado, filtrar produtos, sair e salvar. |
| <a id="s-144"></a>S-144 | Alíquota Automática → lista e nova | Estado de destino e opções da alíquota, incluindo base única. A tela de compras menciona base única/dupla para DIFAL. |
| <a id="s-145"></a>S-145 | Tipos de Documento (Financeiro) → lista e novo | Tipo de documento. Exemplos de catálogo cheque, duplicata, nota fiscal, nota promissória, pedido e recibo. |
| <a id="s-146"></a>S-146 | Tipos de Tratamento → lista e novo | Nome do tratamento. Lista inicial Easy Clean, No-Risk, Optkot e Outros. Alimenta seleção de tratamentos da O.S. |
| <a id="s-147"></a>S-147 | Tipos de Material → lista e novo | Nome do material de lente. Lista inicial policarbonato, resina e Trivex. |
| <a id="s-148"></a>S-148 | Unidades → lista e nova | Sigla e descrição de unidade. Voltar e salvar. Unidades de compra e venda relacionam-se à conversão da entrada. |
| <a id="s-149"></a>S-149 | Cores → lista e nova | Cadastro de cor, voltar e salvar. Usado em atributos do produto. |
| <a id="s-150"></a>S-150 | Tamanhos → lista e novo | Cadastro de tamanho, voltar e salvar. Usado em atributos do produto. |
| <a id="s-151"></a>S-151 | Formatos → lista e novo | Cadastro de formato, voltar e salvar. Usado em atributos do produto. |
| <a id="s-152"></a>S-152 | Origens Cliente → lista e nova | Filtro ativo, cadastro de origem, voltar e salvar. Aparece nas telas de cliente, venda e O.S. |
| <a id="s-153"></a>S-153 | Tipos/Etapas O.S. → lista | Seleção de tipo, novo tipo, nova etapa/fase e cadastrar agora. |
| <a id="s-154"></a>S-154 | Tipos/Etapas O.S. → novo tipo | Dados do tipo e empresa, comportamento da ordem e configuração de impressão. Quantidade de vias após salvar, conteúdo da via da ótica, do cliente e do laboratório. |
| <a id="s-155"></a>S-155 | Tipos/Etapas O.S. → nova etapa/fase | Etapa de um tipo de O.S. selecionado, campos de configuração da etapa, voltar e salvar. As opções condicionais de transição ficaram pendentes. |
| <a id="s-156"></a>S-156 | Situações Contas a Receber → lista e nova | Nova situação, cadastrar agora, formulário da situação e gravar. O painel aponta para este cadastro antes de organizar baixas por situação. |
| <a id="s-157"></a>S-157 | Modelo de permissões → lista e novo | Cadastrar usuário, novo, identificação e painéis de permissões por módulo. Voltar e salvar. |
| <a id="s-158"></a>S-158 | Grupo de permissões → lista e novo | Cadastrar usuário, novo, identificação e painéis de permissões por módulo. Áreas de painel, clientes, produtos/lentes, metas, atendimentos, vendas, pós-venda, trocas, O.S., pedidos integrados, fiscal/SPED, contas, caixa, comissões, integração, estoque, promoção, orçamento, marketing, relatórios e cadastros. |
| <a id="s-159"></a>S-159 | Minhas Empresas → lista e nova | Lista da empresa e status da avaliação. Nova Empresa abre dados principais, endereço, outras informações e regime tributário. |
| <a id="s-160"></a>S-160 | Fornecedores → lista e novo | Busca e exportar. Novo fornecedor com dados principais, endereço, contatos, representantes, mais informações, novo contato, novo representante, voltar e salvar. |
| <a id="s-161"></a>S-161 | Funcionários → lista e novo | Empresa e situação ativo/inativo, novo funcionário, dados principais, função, endereço, observação, QR Code, voltar e salvar. Vendedor alimenta venda, metas, pós-venda, comissões e PIN na fila. |
| <a id="s-162"></a>S-162 | Usuários → lista e novo | Status, novo, usuário, e-mail e limites na lista. Formulário de dados principais e permissões de acesso, perfil, QR Code, voltar e salvar. |
| <a id="s-163"></a>S-163 | Assinaturas | Lista em estado vazio na conta de avaliação. |
| <a id="s-164"></a>S-164 | Integrações → Zeiss | Empresa, fornecedor, ativar integração, parâmetros do boleto no contas a pagar e plano de contas. |
| <a id="s-165"></a>S-165 | Integrações → Mobile | Situação da integração e instruções. Aplicativo Android e QR Code nas telas de cliente, produto, funcionário e usuário. A tela descreve envio de imagem para o cadastro correspondente. |

## Configurações da empresa

**Caminho** · Cadastros → Minhas Empresas → abrir a empresa ou clicar a empresa ativa no menu. As abas compartilham o formulário da empresa e o botão Salvar. A visita foi em leitura.

| ID | Aba ou estado | Campos e efeitos visíveis |
|---|---|---|
| <a id="s-166"></a>S-166 | Dados principais | Razão social, indicador de matriz, fantasia, identificação, dados de endereço, cidade, CNAE, regime e outras informações. |
| <a id="s-167"></a>S-167 | Declaração de Dívida | Configuração do documento emitido a partir de rotinas financeiras. Detalhes das condições de impressão ficaram pendentes. |
| <a id="s-168"></a>S-168 | Termo de Garantia | Parâmetros do termo e seletor de validade com opção de um ano. A venda encaminha a esta aba antes de emitir o termo. |
| <a id="s-169"></a>S-169 | Ordem de Serviço | Configuração da página, leitura de receita por IA, comportamento da O.S., obrigatoriedade de informações, recorte de lente e vínculo com Tipo/Etapas. |
| <a id="s-170"></a>S-170 | Documentos Fiscais | Certificado digital, dados do contador, padrão fiscal de fallback, operação interna e interestadual, CFOP, ICMS e ICMS substituição tributária. |
| <a id="s-171"></a>S-171 | NF-e | Ambientes de homologação e produção, informações adicionais, DANFE normal/retrato e envio de e-mail. |
| <a id="s-172"></a>S-172 | NFC-e | Ambientes de homologação e produção, informações adicionais, DANFE NFC-e e envio de e-mail. |
| <a id="s-173"></a>S-173 | Impressora | Aba de parâmetros de impressão. Detalhe dos dispositivos e formatos ficou pendente. |
| <a id="s-174"></a>S-174 | SMS | Aba de parâmetros do canal da empresa. Modelos, eventos e campanhas ficam em Marketing. |
| <a id="s-175"></a>S-175 | Compras | Política de preço, estoque negativo e diferença de ICMS no custo. Relaciona-se ao cálculo da entrada de produtos. |
| <a id="s-176"></a>S-176 | Vendas | Parâmetros da venda e seleção de categoria financeira. |
| <a id="s-177"></a>S-177 | Orçamentos | Parâmetros do módulo de orçamento. A obrigatoriedade de telefone foi confirmada no formulário da loja. |
| <a id="s-178"></a>S-178 | Contas a pagar | Configurações de comportamento do contas a pagar. |
| <a id="s-179"></a>S-179 | Contas a receber | Configurações do contas a receber e seletor de formato com opção Detalhado. |
| <a id="s-180"></a>S-180 | Financeiro | Controle de cheques por status, data de crédito ou depósito e contas ligadas ao pagamento em cheque. |
| <a id="s-181"></a>S-181 | Produtos | Configuração de transferência, formato de impressão e geração de etiquetas. A aba informa que as escolhas valem para a rede. |
| <a id="s-182"></a>S-182 | Segurança | Política de troca de senha, prazo de validade e Forçar Redefinição. |
| <a id="s-183"></a>S-183 | Cadastro de clientes | Informações obrigatórias da pessoa física por rede e parâmetros de limite de crédito. |

## Validações e ações que exigem novos cenários

| Família | Estado comprovado | Questão em aberto |
|---|---|---|
| Agenda comercial e atendimento | Fila descrita na tela inicial. Pós-venda gerado pela venda de teste. | PIN, regras de perda, etapas futuras e meta por funcionário com dados comparáveis. |
| Clínica e óptica | Receita criada e recuperada. Medidas e grupos de lentes inspecionados. | Efetivação de OCR, recorte e montagem, anexos e integração do laboratório. |
| Orçamentos e promoções | Regras de contato e filtro visíveis. | Converter orçamento, aplicar promoção a venda e verificar combinações de desconto e cashback. |
| Estoque e compras | Entrada, saldo, custo, lançamento financeiro e inventário confirmados. | Transferência entre lojas, inventário com divergência, acerto, importação XML e reversão de compra. |
| Financeiro | Dinheiro, caixa, contas a pagar e baixa parcial confirmados. | Cartão, antecipação, conciliação, renegociação, troca, remessa, retorno e baixa em lote. |
| Fiscal | Cadastro de parâmetros, seletores por tipo, status e opções de documento. | Campos dos formulários específicos de emissão, retornos fiscais e inutilização em ambiente de homologação. |
| Marketing e integrações | Público, previsão, rascunho, modelo e eventos. | Agendamento e envio em canal autorizado, etapas do provedor e retorno de entrega. |
| Administração | Matrizes de permissões e abas por empresa observadas. | Campos condicionados a outros papéis, contas conectadas, mais filiais e módulos contratados. |
