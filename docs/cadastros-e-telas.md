# Telas e cadastros dos oito segmentos

## Páginas de cadastro e edição

Clientes, cadastros operacionais, ordens e filiais usam o mesmo formulário Razor em dois modos, em `/{segmento}/{recurso}/novo` e `/{segmento}/{recurso}/{id}/editar`. A listagem leva à ficha ou ao editor. Salvar retorna à ficha, e Cancelar volta à lista com os filtros disponíveis. Os formulários de cliente, contato, endereço e filial exibem a empresa e a filial de origem. Quando o contexto muda em outra aba, o servidor devolve conflito e pede para reabrir o formulário no contexto correto. A abertura rápida de Suporte Técnico continua no modal. A abertura confere a filial exibida, e a recusa do envio conserva o texto e os anexos selecionados. [Regressão dos oito segmentos](../tests/local-support-actions.mjs)

Extintores, estabelecimentos de SST, cadastros financeiros de Climatização, serviços técnicos de Segurança, recursos de Dedetização, produtos e vasilhames de Água e Gás, unidades de Energia Solar e equipamentos de Locação exibem a empresa e a filial de origem. Salvar compara essa origem com o contexto atual da sessão. A validação ocorre antes de gravar, inclusive quando a filial foi trocada em outra aba. [Cenários e regressão](cobertura.md#filial-de-origem-nos-cadastros-setoriais)

| Segmento | Recurso | Atalho de origem | Rota de criação | Rota de edição | Página Razor e PageModel | Validação e retorno | Evidência |
|---|---|---|---|---|---|---|---|
| Oito segmentos | Cliente ou empregador | Listagem e ficha | `/{segmento}/clientes/novo` | `/{segmento}/clientes/{id}/editar` | `ClientForm.cshtml` e `ClientFormModel` | Permissão de Clientes na filial, versão e contexto do formulário. Climatização mantém a conferência do cadastro inicial. | `local-form-context.mjs` e Chrome a 390 px. |
| Oito segmentos | Filial | Matriz e filiais | `/{segmento}/filiais/novo` | `/{segmento}/filiais/{id}/editar` | `BranchForm.cshtml` e `BranchFormModel` | Administrador, versão e contexto do formulário. | `local-form-context.mjs` e Chrome a 390 px. |
| Oito segmentos | Contato da filial | Listagem e ficha | `/{segmento}/contatos/novo` | `/{segmento}/contatos/{id}/editar` | `ClientDirectoryForm.cshtml` e `ClientDirectoryFormModel` | Permissão de Clientes, vínculo à ficha local, versão e contexto do formulário. | `local-form-context.mjs` e Chrome a 390 px. |
| Oito segmentos | Endereço da filial | Listagem e ficha | `/{segmento}/enderecos/novo` | `/{segmento}/enderecos/{id}/editar` | `ClientDirectoryForm.cshtml` e `ClientDirectoryFormModel` | Permissão de Clientes, vínculo à ficha local, versão e contexto do formulário. | `local-form-context.mjs` e Chrome a 390 px. |
| Medicina e SST | Estabelecimento | Mapa de telas, lista de estabelecimentos e ficha | `/sst/empregadores/novo` | `/sst/empregadores/{id}/editar` | `SstStructureForm.cshtml` e `SstStructureFormModel` | Exige empregador da filial, nome e responsável. Cancelar a edição retorna à ficha do mesmo estabelecimento. A ficha permite arquivar e restaurar. | Navegador interno conferiu os sete campos a 1.280 e 390 px, erros nos dois modos, vínculo ao empregador, edição persistida, arquivamento e restauração. |
| Oito segmentos | Cliente de uma ordem avulsa | **Cadastrar cliente** em Iniciar operação | `/{segmento}/clientes/novo?rascunhoOrdem={id}` | `/{segmento}/clientes/{id}/editar` | `ClientForm.cshtml` e `ClientFormModel` | Exige Operações e Clientes na filial. O formulário da ordem confere o contexto ao abrir o atalho, salvar ou editar. O rascunho dura até 20 minutos e preserva assunto, prazo, responsável, procedimento, cliente anterior e filtros. Salvar seleciona o cliente, e Cancelar conserva a seleção anterior. | `local-form-revocation.mjs` conferiu cancelamento, recusa após revogação, criação e edição da ordem com o novo cliente nos oito segmentos. O navegador interno confirmou a recusa após retirar Clientes em Extintores. |
| Extintores | Extintor por número de série | Lista de extintores e ficha | `/extintores/cadastros/novo` | `/extintores/cadastros/{id}/editar` | `CatalogForm.cshtml` e `CatalogFormModel` | Cliente da filial, série, local, agente e capacidade. A edição preserva a série do extintor. | Navegador interno conferiu os onze campos a 390 e 1.280 px, erro de capacidade, dados preservados e alteração de local no mesmo registro. |
| Segurança Eletrônica | Serviço técnico | Lista de serviços e ficha | `/seguranca/servicos/novo` | `/seguranca/servicos/{id}/editar` | `SecurityServiceForm.cshtml` e `SecurityServiceFormModel` | Nome obrigatório, descrição opcional e conferência da empresa e da filial antes de salvar. | A regressão HTTP conferiu criação e edição, versão desatualizada e bloqueio após trocar de filial. |
| Segurança Eletrônica | Peça de estoque | Mapa de telas, estoque de peças e ficha | `/seguranca/pecas/novo` | `/seguranca/pecas/{id}/editar` | `SecurityPartForm.cshtml` e `SecurityPartFormModel` | Nome e local obrigatórios. Saldo inicial disponível na criação pelo administrador. O cadastro e a edição recusam gravação quando a empresa ou a filial mudou. | Navegador interno conferiu os quatro campos comuns, validação, edição e recusa depois da troca de filial. `local-security-part-form.mjs` confirmou 409 nos dois modos e ausência de gravação indevida. |
| Dedetização | Veículo ou equipe de campo | Mapa de telas, lista de recursos e ficha | `/dedetizacao/veiculos/novo` | `/dedetizacao/veiculos/{id}/editar` | `PestResourceForm.cshtml` e `PestResourceFormModel` | Identificação, tipo, responsável e disponibilidade. A edição mantém o tipo. | Navegador interno conferiu seis campos nas duas larguras, validação, atualização das observações e retorno ao estado ativo após arquivar e restaurar. |
| Água e Gás | Tipo de vasilhame | Carteira de vasilhames e lista de tipos | `/agua-e-gas/vasilhames/tipos/novo` | `/agua-e-gas/vasilhames/tipos/{id}/editar` | `WaterVesselTypes.cshtml` e `WaterVesselTypesModel` | Nome obrigatório e produtos da própria filial. A lista leva ao formulário e Salvar abre o tipo gravado. | Navegador interno conferiu os controles nas duas larguras, validação de nome, edição no mesmo tipo e produto vinculado após recarregar. |
| Locação | Equipamento no acervo | Lista do acervo e ficha | `/locacao/cadastros/novo` | `/locacao/cadastros/{id}/editar` | `CatalogForm.cshtml` e `CatalogFormModel` | Cadastro com código patrimonial, nome, categoria e quantidade. A criação pode registrar códigos adicionais. A edição mantém o código da unidade. | Navegador interno conferiu os campos comuns nas duas larguras, validação da categoria e alteração de nome após recarregar. |
| Água e Gás | Endereço de entrega | Pedido com tabela de preços | `/agua-e-gas/enderecos/novo?cliente={id}&ordem={id}&rascunho={id}` | `/agua-e-gas/enderecos/{id}/editar` | `ClientDirectoryForm.cshtml` e `ClientDirectoryFormModel` | O cadastro pela ordem fixa o cliente da filial e exige bairro. Salvar retorna ao pedido com o novo endereço selecionado. Cancelar retorna com a seleção anterior. O rascunho temporário guarda os dados preenchidos por até 20 minutos na instância web | Navegador interno conferiu cancelamento, retorno com quantidade, modalidade, canal e pagamento preservados, seleção do endereço e registro do pedido com a tarifa do bairro. MySQL conferiu a recusa de endereço de outro cliente e o isolamento da filial. |
| Locação | Cliente da solicitação pública | Solicitação pendente do catálogo | `/locacao/clientes/novo?pedidoLocacao={id}&voltar={origem}` | `/locacao/clientes/{id}/editar` | `ClientForm.cshtml` e `ClientFormModel` | O cadastro abre com nome e telefone preenchidos. Salvar vincula o cliente à solicitação na mesma transação e retorna à ficha. Cancelar preserva o caminho para a lista filtrada | Navegador interno conferiu cancelamento, seleção após reabrir a página, prévia e geração de orçamento com o vínculo. MySQL conferiu versão desatualizada, duplicidade e conversão em reserva. |
| Extintores | Fornecedor da compra | Formulário de compra nova ou pendente | `/extintores/fornecedores/novo?rascunhoCompra={id}` | `/extintores/fornecedores/{id}/editar` | `WorkshopSupplierForm.cshtml` e `WorkshopSupplierFormModel` | O administrador volta à compra com filtros, lotes e demais campos preservados. Salvar seleciona o novo fornecedor. Cancelar conserva o fornecedor anterior | Navegador interno conferiu sete campos da compra em ambos os modos, o retorno ao cancelar e a gravação da compra de R$ 83,20. |
| Extintores | Material da compra | Formulário de compra nova ou pendente e lista de estoque | `/extintores/estoque/novo?rascunhoCompra={id}` | `/extintores/estoque/{id}/editar` | `WorkshopStockForm.cshtml` e `WorkshopStockFormModel` | Na compra, Salvar conserva os itens e filtros anteriores e acrescenta o código do novo lote com quantidade a preencher. Cancelar retorna ao rascunho original. Na edição, código, categoria, lote e unidade ficam fixos e o saldo atual substitui o inicial | Navegador interno conferiu os sete campos comuns a 390 e 1.280 px, a compra com dois lotes, a edição persistida do material e a rejeição após alteração concorrente da compra. `checkWorkshopPurchaseMaterial` conferiu a validação e o retorno por HTTP. |
| Água e Gás | Fornecedor da compra | Formulário de compra nova ou a receber | `/agua-e-gas/compras/fornecedores/novo?rascunhoCompra={id}` | `/agua-e-gas/compras/fornecedores/{id}/editar` | `WaterSupplierForm.cshtml` e `WaterSupplierFormModel` | O administrador com permissão financeira volta à compra com filtros, produto, quantidade, valor e data preservados. O rascunho exige a versão atual e a mesma filial | Navegador interno conferiu cinco campos da compra em ambos os modos, gravação de R$ 51,00, edição para R$ 53,00, conflito e recusa após troca de filial. |
| Locação | Fornecedor da compra | Formulário de compra nova ou em rascunho | `/locacao/fornecedores/novo?rascunhoCompra={id}` | `/locacao/fornecedores/{id}/editar` | `WorkshopSupplierForm.cshtml` e `WorkshopSupplierFormModel` | O administrador com permissão financeira volta à compra com datas, referência e itens preservados. Salvar seleciona o novo fornecedor e permite gerar a prévia | Navegador interno conferiu 12 campos da compra com dois itens, incluindo a opção de cadastrar no acervo, cancelamento, prévia e gravação de R$ 225,00. |
| Dedetização | Área e ponto da inspeção | Formulário de inspeção avulsa ou vinculada à ordem | `/dedetizacao/areas-pragas/novo?rascunhoInspecao={id}` | `/dedetizacao/areas-pragas/{id}/editar` | `PestAssetForm.cshtml` e `PestAssetFormModel` | O administrador escolhe uma área ativa ou cadastra a área e segue para o ponto. O ponto herda o local da área. Salvar seleciona o ponto e repõe os dados da inspeção. Cancelar volta ao rascunho original. A ordem exige o cliente da filial e permanece ativa durante o cadastro | Navegador interno conferiu sete campos em tela larga e a 390 px, cadastro pelos dois caminhos, edição e histórico. O teste dirigido HTTP conferiu recusa de cliente e categoria divergentes, reenvio, inspeção avulsa, troca de filial e ordem arquivada. |
| Extintores | Frente de caixa | Nova venda na lista e Editar venda na ficha de rascunho | `/extintores/balcao/novo` | `/extintores/balcao/{id}/editar` | `WorkshopCounterForm.cshtml` e `WorkshopCounterFormModel` | Filial, cliente, valores, saldo e versão. Salvar abre a ficha e Cancelar volta à origem | Navegador interno conferiu a mesma ordem dos controles, criação de dois itens, edição no mesmo protocolo e cancelamento. O cenário MySQL conferiu estoque, caixa, recibo e isolamento. |
| Extintores | Documentos fiscais | Lista, venda confirmada, cobrança por ordem e ordem faturada | `/extintores/fiscal/novo` | `/extintores/fiscal/{id}/editar` | `FiscalForm.cshtml` e `FiscalFormModel` | Tipo, ambiente, origem da filial e integridade da prévia. A edição preserva tipo e origem. Salvar volta à ficha | Navegador interno conferiu abertura pela venda, prévia, cadastro e edição no mesmo protocolo. O cenário MySQL conferiu as origens, as permissões, o PDF e as tentativas. |
| Climatização | Conexão Sitrad | Monitoramento e lista de conexões | `/climatizacao/integracoes/sitrad/nova` | `/climatizacao/integracoes/sitrad/{id}/editar` | `ClimateSitradForm.cshtml` e `ClimateSitradFormModel` | Administrador com Operações. Cliente opcional da filial, servidor HTTPS e senha protegida. A edição permite conservar a senha. Salvar volta à ficha e Cancelar conserva a lista ou a ficha de origem. | HTTP conferiu o formulário, salvamento, edição concorrente, ocultação da senha e isolamento. MySQL conferiu a proteção da senha e a revogação. |
| Climatização | Ponto de leitura Sitrad | Ficha da conexão | `/climatizacao/integracoes/sitrad/{id}/pontos/novo` | `/climatizacao/integracoes/sitrad/{id}/pontos/{sensor}/editar` | `ClimateSitradPointForm.cshtml` e `ClimateSitradPointFormModel` | Sensor Sitrad ativo, instrumento e canal. A edição fixa o sensor, e a origem da leitura fica preservada quando há histórico. Salvar e Cancelar voltam à conexão. | HTTP conferiu o vínculo e o recebimento da leitura. MySQL conferiu o registro, o reenvio e a abertura de ordem pelo alarme. |
| Climatização | Lançamento financeiro | Recebimentos, cliente, fornecedor, contrato ou ordem | `/climatizacao/recebimentos/novo` | `/climatizacao/recebimentos/{id}/editar` | `ClimateBillForm.cshtml` e `ClimateBillFormModel` | Administrador com Financeiro. Valor total, primeiro vencimento, até 24 parcelas, observação e baixa inicial. A edição da parcela conserva os vínculos de origem da série. | Navegador interno conferiu criação pela ficha do fornecedor, erro de valor, vínculos preservados, edição do mesmo lançamento e consulta após recarregar. HTTP conferiu a baixa e o CSV. MySQL conferiu o reenvio, estorno e isolamento. |
| Climatização | Centro de custo | Menu lateral, lançamentos e resultado por período | `/climatizacao/financeiro/centros-custo/novo` | `/climatizacao/financeiro/centros-custo/{id}/editar` | `ClimateCostCenterForm.cshtml` e `ClimateCostCenterFormModel` | Administrador com Financeiro. Nome único por filial. Salvar abre a ficha e Cancelar conserva o período e o filtro. | Navegador interno conferiu cadastro e edição no mesmo formulário, rejeição de nome em branco, retorno ao período filtrado e persistência. HTTP conferiu o arquivamento e o resultado. MySQL conferiu vínculos, datas dos estornos e isolamento. |
| Climatização | Fornecedor | Menu lateral, lista de fornecedores e carteira de lançamentos | `/climatizacao/financeiro/fornecedores/novo` | `/climatizacao/financeiro/fornecedores/{id}/editar` | `ClimateSupplierForm.cshtml` e `ClimateSupplierFormModel` | Administrador com Financeiro. Nome obrigatório, CPF ou CNPJ opcional e único por filial, telefone opcional. Salvar abre a ficha e Cancelar volta ao contexto. | Navegador interno conferiu os três campos, rejeição de documento incompleto, retorno à busca e edição no mesmo registro. A ficha abriu uma nova despesa com o fornecedor selecionado. HTTP conferiu histórico e ações em lote. MySQL conferiu pagamentos, estornos e isolamento. |
| Climatização | Categoria financeira | Menu lateral, lista de categorias e carteira de lançamentos | `/climatizacao/financeiro/categorias/nova?tipo={tipo}` | `/climatizacao/financeiro/categorias/{id}/editar` | `ClimateFinancialCategoryForm.cshtml` e `ClimateFinancialCategoryFormModel` | Administrador com Financeiro. Tipo fixado após criar, nome único por tipo e filial. Salvar abre a ficha e Cancelar volta ao contexto. | Navegador interno conferiu cadastro como Despesa, erro de nome, alteração do nome no mesmo registro, tipo bloqueado na edição e retorno à busca. HTTP conferiu a validade do tipo e o arquivamento. MySQL conferiu histórico, recorrência automática e isolamento. |
| Climatização | Conta do financeiro | Contas e caixa e ficha do lançamento | `/climatizacao/financeiro/contas/nova` | `/climatizacao/financeiro/contas/{id}/editar` | `ClimateCashAccountForm.cshtml` e `ClimateCashAccountFormModel` | Administrador com Financeiro. Nome único na filial, tipo e saldo inicial datado. Na ficha do lançamento, Salvar volta com a nova conta selecionada e Cancelar volta ao lançamento. | Navegador interno conferiu quatro campos nos dois modos, data obrigatória para saldo inicial, saldo exibido e mudança de nome persistida. HTTP conferiu erros de edição, retorno e seleção pelo lançamento. MySQL verificou isolamento, versão e histórico. |
| Climatização | Sensor | Lista, ambiente ou equipamento | `/climatizacao/sensores/novo` | `/climatizacao/sensores/{id}/editar` | `ClimateSensorForm.cshtml` e `ClimateSensorFormModel` | Faixa, unidade, conexão e vínculo no contexto da filial. Salvar volta à ficha | Navegador interno conferiu cadastro, edição e os mesmos 12 controles na largura de 390 px. |
| Climatização | Fabricante e tipo de equipamento | Menu Ativos e locais, listagem e formulário de modelo | `/climatizacao/fabricantes/novo` e `/climatizacao/tipos-equipamentos/novo` | `/climatizacao/fabricantes/{id}/editar` e `/climatizacao/tipos-equipamentos/{id}/editar` | `ClimateForm.cshtml` e `ClimateFormModel` | Nome único por categoria e filial. O atalho conserva campos e filtros do modelo, seleciona o cadastro gravado e revalida a versão. O arquivamento exige que os modelos ativos sejam reclassificados ou arquivados primeiro | Navegador interno conferiu os mesmos campos de cadastro e edição a 390 e 1.280 px, cancelamento, seleção, alteração de nome, filtros, arquivamento e restauração. |
| Climatização | Modelo de equipamento | Lista de modelos, fabricante ou tipo | `/climatizacao/modelos-equipamentos/novo` | `/climatizacao/modelos-equipamentos/{id}/editar` | `ClimateForm.cshtml` e `ClimateFormModel` | Fabricante e tipo ativos da filial, capacidade, refrigerante, dados técnicos e controle de versão. A ficha e o equipamento abrem as classificações vinculadas | Navegador interno conferiu os seis campos comuns, gravação a partir dos cadastros vinculados, edição concorrente e capacidade e refrigerante herdados no equipamento. |
| Climatização | Regra de alarme | Ficha do sensor | `/climatizacao/sensores/{sensor}/regras/nova` | `/climatizacao/sensores/{sensor}/regras/{id}/editar` | `ClimateAlarmRuleForm.cshtml` e `ClimateAlarmRuleFormModel` | Faixa, duração, responsável e sensor original. Salvar volta às regras do sensor | Navegador interno conferiu prévia, mesmos campos e persistência da revisão. O teste MySQL conferiu a regra aplicada à ordem. |
| Energia Solar | Unidade consumidora | Carteira e ficha do cliente | `/energia-solar/unidades/novo` | `/energia-solar/unidades/{id}/editar` | `SolarUnitForm.cshtml` e `SolarUnitFormModel` | Cliente e instalação na filial. O identificador se mantém na edição. Salvar abre a ficha | Navegador interno conferiu cadastro, edição, conta privada e nove controles em tela estreita. A nova rodada confirmou ordem dos campos em duas larguras, erro de identificação e alteração de cidade na mesma unidade. |
| Energia Solar | Cenário de consumo | Carteira e ficha da unidade consumidora | `/energia-solar/consumo/novo` | `/energia-solar/consumo/{id}/editar` | `SolarPremiseForm.cshtml` e `SolarPremiseFormModel` | Unidade, período, tarifa, meta e revisão. Salvar abre a ficha para conferência | Navegador interno conferiu prévia e os mesmos 9 controles a 390 px. |
| Energia Solar | Oportunidade | Funil e ficha da unidade consumidora | `/energia-solar/oportunidades/novo` | `/energia-solar/oportunidades/{id}/editar` | `SolarOpportunityForm.cshtml` e `SolarOpportunityFormModel` | Unidade ativa, responsável permitido e edição por versão. Salvar abre a ficha | Navegador interno conferiu 8 controles em tela estreita e abertura da operação com a revisão selecionada. |
| Energia Solar | Material comercial | Menu Comercial, lista e histórico | `/energia-solar/marketing/novo` | `/energia-solar/marketing/{id}/editar` | `SolarCommercialForm.cshtml` e `SolarCommercialFormModel` | Nome e tipo no cadastro. A publicação exige conteúdo e fixa a revisão. O tipo fica bloqueado na edição. Salvar preserva a origem da navegação | Navegador interno conferiu os mesmos cinco campos em tela larga e a 390 px, prévia dos três tipos, edição e vínculo da campanha ao CRM. |
| Energia Solar | Item do projeto | Catálogo e ficha do item | `/energia-solar/catalogo/novo` | `/energia-solar/catalogo/{id}/editar` | `SolarCatalogForm.cshtml` e `SolarCatalogFormModel` | Campos condicionados à categoria e preço sujeito a permissão. Salvar abre a ficha | Navegador interno conferiu campos em Módulo, Inversor e Serviço, edição e consulta pela API. |
| Energia Solar | Fonte de geração | Lista e ficha da referência | `/energia-solar/irradiancia/novo` | `/energia-solar/irradiancia/{id}/editar` | `SolarSourceForm.cshtml` e `SolarSourceFormModel` | Prévia do PVGIS ou entrada técnica identificada. Salvar abre a ficha versionada | Navegador interno consultou o PVGIS e salvou as duas modalidades. |
| Energia Solar | Dimensionamento | Lista de cenários e etapa da operação | `/energia-solar/dimensionamento/novo` | `/energia-solar/dimensionamento/{id}/editar` | `SolarSizingForm.cshtml` e `SolarSizingFormModel` | Cálculo por consumo, módulo, área e geração. Conferência libera a seleção para a etapa | Navegador interno conferiu a edição, a seleção, o registro na ordem e o valor lido pela API. |
| Energia Solar | Desenho e arranjo | Engenharia, dimensionamento ou etapa de proposta | `/energia-solar/projeto-tecnico/novo` | `/energia-solar/projeto-tecnico/{id}/editar` | `SolarLayoutForm.cshtml` e `SolarLayoutFormModel` | Operação com dimensionamento registrado, modelo de inversor, distribuição em fileiras, área, sombreamento e planta privada. Aprovação vincula a revisão | Navegador interno conferiu os nove controles em tela larga e estreita, download, emissão de proposta e referência na instalação. |
| Energia Solar | Comparação de cenários | Engenharia, dimensionamento ou etapa de proposta | `/energia-solar/cenarios/novo` | `/energia-solar/cenarios/{id}/editar` | `SolarComparisonForm.cshtml` e `SolarComparisonFormModel` | Dois dimensionamentos conferidos da mesma operação liberam a prévia. Aplica o consumo e a tarifa de referência, as premissas e os custos de cada alternativa | Navegador interno conferiu 12 controles com duas alternativas, edição, arquivo, restauração e vínculo com a proposta. |
| Energia Solar | Propostas e versões | Comercial, operação ou etapa de proposta | `/energia-solar/propostas/novo` | `/energia-solar/propostas/{id}/editar` | `SolarProposalForm.cshtml` e `SolarProposalFormModel` | Arranjo aprovado fornece equipamentos e quantidades. O rascunho guarda itens, custos, margem, validade, pagamento e modelo. Nova revisão conserva a publicação anterior | Navegador interno conferiu 12 controles com três itens em tela larga e estreita, prévia, comparação e emissão de duas revisões. |
| Energia Solar | Aceite da proposta | Revisão registrada ou etapa de aceite | `/energia-solar/aceite/novo?proposta={id}` | `/energia-solar/aceite/{id}/editar` | `SolarAcceptanceForm.cshtml` e `SolarAcceptanceFormModel` | Responsável, data dentro da validade, comprovante privado e observações. A confirmação segue a regra de aprovação da etapa | Navegador interno conferiu os quatro controles em tela larga e estreita, download privado, confirmação e conversão. |
| Energia Solar | Projeto fotovoltaico | Aceite confirmado ou etapa de projeto | `/energia-solar/projetos/novo?aceite={id}` | `/energia-solar/projetos/{id}/editar` | `SolarProjectForm.cshtml` e `SolarProjectFormModel` | Título, responsável na filial, datas e tarefas iniciais. A conversão mantém a referência à revisão aceita e cria um projeto por operação | Navegador interno conferiu os cinco controles, edição de prazo, registro técnico e avanço para Instalação. |
| Energia Solar | Tarefa de instalação | Agenda, projeto fotovoltaico e etapa de instalação | `/energia-solar/instalacao/novo?projeto={id}` | `/energia-solar/instalacao/{id}/editar` | `SolarTaskForm.cshtml` e `SolarTaskFormModel` | Projeto registrado, responsável da ordem, equipe, horário, checklist, relato e fotos. Salvar volta à ficha | Navegador interno conferiu os mesmos campos em tela larga e a 390 px, edição de horário, download e conclusão on-line e pelo modo de campo. |
| Energia Solar | Documento técnico | Biblioteca, projeto fotovoltaico, homologação ou entrega | `/energia-solar/documentos/novo?projeto={id}` | `/energia-solar/documentos/{id}/editar` | `SolarTechnicalForm.cshtml` e `SolarTechnicalFormModel` | Projeto registrado, título, tipo, responsável, revisão de origem, observações e anexo. A publicação conserva a revisão e seu arquivo | Navegador interno conferiu os mesmos seis campos em tela larga e a 390 px, prévia, histórico, dois downloads e termo de entrega. |
| Energia Solar | Homologação de conexão | Projeto, carteira ou etapa da ordem | `/energia-solar/homologacao/novo?projeto={id}` | `/energia-solar/homologacao/{id}/editar` | `SolarConnectionForm.cshtml` e `SolarConnectionFormModel` | Projeto com instalação registrada, distribuidora, protocolo, data, retorno e comprovante. A reapresentação registra nova tentativa e conserva as anteriores | Navegador interno conferiu os cinco campos em tela larga e a 390 px, protocolo, pendência, reapresentação, comprovante e liberação da entrega. |
| Energia Solar | Entrega técnica e histórico | Projeto, carteira ou etapa da ordem | `/energia-solar/entrega-tecnica/novo?projeto={id}` | `/energia-solar/entrega-tecnica/{id}/editar` | `SolarHandoverForm.cshtml` e `SolarHandoverFormModel` | Projeto homologado, responsável, recebedor, data, documentação, observações e comprovante. Prévia, aprovação interna e termo emitido pela ordem | Navegador interno, API, termo emitido e teste com revisão documental posterior. |
| Locação | Manutenção de equipamentos | Lista de manutenção e ficha do acervo | `/locacao/manutencao/novo` | `/locacao/manutencao/{id}/editar` | `RentalMaintenanceForm.cshtml` e `RentalMaintenanceFormModel` | Equipamento ativo, vínculo de origem preservado, datas válidas, responsável da filial e controle de versão. Salvar abre a ficha com atalho de retorno | Navegador interno conferiu sete campos a 390 e 1.280 px, alteração da previsão, retorno ao acervo, bloqueio e liberação no calendário. |
| Locação | Tabela de preços por período | Menu Acervo e disponibilidade e ficha do equipamento | `/locacao/tabela-precos/novo` | `/locacao/tabela-precos/{id}/editar` | `RentalRateForm.cshtml` e `RentalRateFormModel` | Equipamento ativo, vigência sem duplicidade, pelo menos uma tarifa positiva e frete opcional. A tabela mantém o equipamento e a vigência na edição | Navegador interno conferiu os oito controles a 390 e 1.280 px, prévia de oito dias, edição e atalho para orçamento. |
| Locação | Orçamento | Menu, disponibilidade, tarifa e etapa da locação | `/locacao/orcamentos/novo` | `/locacao/orcamentos/{id}/editar` | `RentalQuoteForm.cshtml` e `RentalQuoteFormModel` | Cliente e equipamentos da filial, período, tarifa vigente, frete, desconto e solicitação de nota. Salvar preserva a composição. A resposta do cliente controla a conversão em reserva | Navegador interno conferiu os 11 controles a 390 e 1.280 px, alteração de frete, aprovação, reserva e vínculo no calendário. |
| Locação | Reserva | Carteira de reservas, calendário ou orçamento aprovado | `/locacao/reservas/novo` | `/locacao/reservas/{id}/editar` | `RentalBookingForm.cshtml` e `RentalBookingFormModel` | Cliente e equipamentos da filial, período, validade e valor acordado na reserva avulsa. A reserva vinculada usa os dados do orçamento aprovado. Salvar abre a ficha | Navegador interno conferiu os seis controles a 390 e 1.280 px, bloqueios concorrentes, confirmação, etapa de contrato e cancelamento. |
| Locação | Alteração de contrato | Menu Orçamentos e reservas, contrato ou ficha de reserva vinculada | `/locacao/prorrogacoes/novo` | `/locacao/prorrogacoes/{id}/editar` | `RentalAmendmentForm.cshtml` e `RentalAmendmentFormModel` | Contrato registrado, tipo, motivo, nova data posterior e valor acordado para prorrogação. Salvar abre o rascunho com prévia e confirmação | Navegador interno conferiu os cinco controles da prorrogação e os três do cancelamento, persistência da nova data e liberação no calendário. |
| Locação | Equipamento no catálogo público | Menu Orçamentos e reservas ou ficha do acervo | `/locacao/catalogo-publico/novo` | `/locacao/catalogo-publico/{id}/editar` | `RentalCatalogListingForm.cshtml` e `RentalCatalogListingFormModel` | Equipamento da filial, categoria, apresentação, canal de contato e visibilidade. Salvar abre a ficha e conserva o atalho de retorno ao acervo | Navegador interno conferiu os cinco controles a 390 e 1.280 px, edição persistida e prévia da página. |
| Locação | Agenda de entregas | Menu Entregas e retiradas ou etapa do contrato | `/locacao/entregas/novo` | `/locacao/entregas/{id}/editar` | `RentalDeliveryForm.cshtml` e `RentalDeliveryFormModel` | Contrato, endereço, data, horário e responsável da filial. O período e o acervo vêm da reserva. A edição mantém o contrato | Navegador interno conferiu os cinco campos a 390 e 1.280 px, validação de data nos dois modos e persistência do reagendamento. |

## Acompanhamento e gestão

- `/{segmento}/fluxo` mostra as operações recentes e as etapas autorizadas. O menu, a busca e o mapa de telas usam a mesma navegação.
- `/{segmento}/operacao/{etapa}` mostra a fila da etapa e os registros já feitos. A ficha registra a etapa no histórico da própria ordem. As telas especializadas que exigem entidades ou regras adicionais continuam descritas como parciais na matriz.
- `/{segmento}/filiais`, `/{segmento}/indicadores`, `/{segmento}/auditoria`, `/{segmento}/exportacoes` e `/{segmento}/configuracao/versoes` concentram as ações administrativas correspondentes. Os relatórios e os arquivos CSV e PDF usam a mesma consulta.

## Ações de cadastro

| Tela | Ações disponíveis |
|---|---|
| Clientes | Cadastrar, consultar, editar, arquivar por filial e restaurar. Nome e documento são da empresa. Endereço, contato e e-mail são da filial. |
| Contatos da filial | Listar, consultar, cadastrar, editar, arquivar e restaurar vários contatos por cliente da filial. A preferência por e-mail ou telefone exige o respectivo dado. |
| Endereços da filial | Listar, consultar, cadastrar, editar, arquivar e restaurar vários locais por cliente da filial, com logradouro, número, cidade, UF e CEP opcional. |
| Administração | Consultar e editar o perfil da empresa, criar e editar filiais, arquivar e restaurar filiais, convidar usuários, editar vínculos e revogar convites pendentes. |
| Operações | Criar, consultar, editar os dados da operação, arquivar e restaurar. A troca de cliente está disponível antes da primeira etapa. A atribuição de responsável cabe ao administrador. |
| Configuração do fluxo | Publicar versões, consultar a configuração histórica e republicar uma versão como nova. A operação conserva a versão usada na abertura. |
| Configuração do segmento | Atualizar nome exibido, nome do modo de campo, cor, logotipo e descrição para a equipe. |
| Modelos de documentos | Cadastrar, editar, salvar rascunho, gerar prévia, publicar revisão, consultar histórico, arquivar e restaurar. |
| Regras de aprovação | Cadastrar, editar, testar com exemplo, arquivar e restaurar regras por etapa. A fila da filial leva às decisões registradas na ordem. |
| Etapas e transições | Cadastrar, configurar, arquivar e restaurar etapas adicionais. Definir posição, responsável, classificação de acesso, evidências e condição. Simular o destino e publicar uma versão do fluxo. |
| Chamados | Abrir, consultar, responder, editar os dados do chamado, cancelar e reabrir. As mensagens, os anexos e as mudanças de situação continuam no histórico. |
| Cadastros operacionais | Cadastrar, consultar, editar, arquivar e restaurar os itens da filial. A busca aceita nome e código. |

O arquivamento é reversível. Uma operação em andamento com etapas já registradas precisa ser concluída para arquivamento. A filial pode ser arquivada por administrador em outra unidade, após concluir suas operações e seus chamados em aberto. Os registros de operações concluídas continuam disponíveis nos relatórios.

Os contatos e endereços detalhados ficam em `/{segmento}/contatos` e `/{segmento}/enderecos`, disponíveis também na ficha do cliente com o filtro da filial. A ficha conserva os campos de referência de endereço, contato e e-mail que já existiam. Quando o cliente é arquivado, os cadastros vinculados passam para a consulta de arquivados e conservam a situação que tinham. O histórico da auditoria registra as consultas e as alterações com autor, horário e escopo.

Em `/{segmento}/configuracao/aparencia`, o administrador com acesso administrativo à matriz configura a apresentação da própria empresa. As filiais veem o nome, a cor e o logotipo no ambiente autenticado. A descrição aparece no painel e o nome da operação de campo aparece no menu, na busca, no mapa, no aplicativo instalável e na página de campo offline. A marca Tonni identifica o cabeçalho. O catálogo público e o login usam a marca do produto antes da seleção do contexto.

Em `/{segmento}/configuracao/modelos`, o administrador com acesso à matriz mantém modelos de relatório, certificado, termo e contrato. A prévia usa dados fictícios. Cada revisão publicada registra autor, data, texto e descrição da alteração. Na configuração do fluxo, é possível selecionar a revisão publicada para o PDF final. Novas ordens recebem a versão de fluxo em vigor e a revisão do documento fica vinculada a ela. O PDF substitui as variáveis pelos dados da ordem e inclui o histórico permitido ao usuário.

Em `/{segmento}/configuracao/aprovacoes`, o administrador com acesso à matriz define a etapa, o aprovador, a condição e a data de vigência. A regra pode valer sempre, quando um campo estiver preenchido ou quando tiver um valor escolhido. A vigência considera a data de abertura da ordem. Cada alteração publica uma versão do fluxo para novas ordens. Quando várias regras se aplicam, o administrador com acesso à matriz decide se uma delas exigir esse acesso.

A fila em `/{segmento}/aprovacoes` exibe as solicitações que o administrador pode decidir na filial. A ordem só avança após a aprovação por outro usuário autorizado. Na devolução, a justificativa fica no histórico e o responsável pode corrigir e reenviar a etapa. Em SST, uma decisão clínica também exige autorização clínica. Após sincronizar uma etapa de campo sujeita à regra, o dispositivo mostra **Aguardando aprovação**.

Em `/{segmento}/configuracao/etapas`, o administrador com acesso à matriz configura o nome e o responsável das etapas do produto, quais campos opcionais passam a ser obrigatórios e o destino quando uma condição se aplica. A equipe autorizada, o responsável atribuído ou o administrador da filial podem ser definidos como responsáveis. A simulação usa um valor de exemplo e a ordem segue a sequência padrão quando a condição não é satisfeita. É possível manter a ordem na etapa para revisão. O registro aparece no histórico e os efeitos da etapa aguardam um registro que permita continuar.

Climatização permite seguir do PMOC para a execução quando a agenda é tratada à parte. Segurança Eletrônica permite seguir do equipamento para a ordem quando a etapa de ocorrência é dispensável. Dedetização permite seguir do certificado para a cobrança quando não há retorno. A configuração rejeita desvios sobre etapas com aprovações ativas, requisitos adicionais ou responsáveis específicos. Cada ordem usa a versão publicada na abertura.

Visão geral e relatórios exibem resultados calculados. Modo de campo registra evidências e andamento nas operações atribuídas. A troca de empresa e filial seleciona o contexto. Minha conta e as telas de acesso gerenciam a sessão e a recuperação. As ferramentas de energia solar e água e gás calculam estimativas e rotas. A tela do eSocial registra solicitações e retornos no contexto de uma operação clínica autorizada.

## Telas do modo de campo

Abra **Modo de campo** com conexão para preparar as ordens atribuídas. As rotas abaixo ficam na pasta de cada um dos oito segmentos e podem ser abertas sem conexão após essa preparação.

| Rota | Informações e ação |
|---|---|
| `/campo` | Ordens executáveis atribuídas, por prazo e em páginas de até 20 itens. Cada ordem abre o formulário da etapa e tem atalho para o checklist. |
| `/campo/checklist` | Respostas da etapa, conferência de identificação, evidências e conclusão e observações. |
| `/campo/fotos` | Captura e prévia da foto, descrição, data, observações e arquivos previstos na etapa. |
| `/campo/assinatura` | Assinatura desenhada, nome, vínculo com a visita e confirmação de ciência. |
| `/campo/andamento` | Registro de **Em execução** e **Aguardando revisão** no histórico. **Concluído** envia o rascunho completo e segue as validações, transições e aprovações que valem para a ordem. |
| `/campo/sincronizacao` | Ordem, etapa, filial, horário e situação dos envios. Permite filtrar, solicitar sincronização quando conectado e voltar às ordens que exigem revisão. |

Após a preparação, **Anterior** e **Próxima** percorrem as ordens mesmo sem conexão. Ordens que aguardam decisão ou que o técnico não pode executar ficam fora da lista. Se uma página falhar durante a atualização, a lista preparada e os rascunhos continuam disponíveis. Use **Salvar no dispositivo** antes de mudar de tela. O rascunho é identificado pelo segmento, usuário, empresa, filial, ordem e etapa. A sincronização é automática ao recuperar a conexão ou reabrir a aplicação. Se o serviço ficar temporariamente indisponível, a fila conserva o envio e tenta novamente enquanto a tela estiver aberta e conectada. A espera termina após 30 segundos por consulta ou 90 segundos por envio, incluindo o recebimento da resposta completa. Quando o servidor já tiver gravado a conclusão, a fila recupera o resultado da mesma operação, incluindo a aprovação quando já tiver sido decidida. O histórico conserva as evidências e o dispositivo libera o rascunho após confirmar a sincronização. Dados clínicos e financeiros são tratados nas telas online.

Se o acesso for revogado ou a ordem for reatribuída antes do envio, a fila retira os dados da ordem e conserva apenas a situação, o horário e a referência técnica do envio. Use **Limpar da fila** para retirar o comprovante. A troca de filial preserva as pendências da filial anterior enquanto o técnico ainda puder operar nela. Uma falha temporária adia os envios daquela ordem. A fila continua com as demais. Um conflito conserva o rascunho e os registros posteriores da mesma etapa para **Revisar na ordem** quando a ordem continua disponível.

Ao selecionar **Sair**, o Tonni interrompe a fila nas abas abertas do segmento e apaga as ordens, os rascunhos e os envios ainda armazenados no dispositivo. A próxima conta prepara a própria lista ao abrir o modo de campo com conexão.

## Cadastros específicos

| Segmento | Cadastro operacional | Etapa que sugere os códigos |
|---|---|---|
| Extintores | Extintores por número de série | Recebimento e coleta vinculam os números de série do cadastro |
| Medicina e SST | Trabalhadores por matrícula ou referência | Empregador e trabalhador |
| Climatização | Equipamentos de climatização | Equipamento |
| Segurança Eletrônica | Equipamentos monitorados | Central ou equipamento |
| Dedetização | Produtos de aplicação | Aplicação e evidências |
| Água e Gás | Produtos, preço e estoque | Produto, preço e estoque |
| Energia Solar | Unidades consumidoras | Potencial cliente e unidade consumidora |
| Locação | Acervo de equipamentos | Acervo e disponibilidade |

O estoque usa o mesmo saldo movimentado pelas operações de Água e Gás. O acervo de Locação verifica reservas e manutenções abertas ao arquivar um equipamento. Os cadastros de trabalhadores guardam identificação operacional e função. A autorização clínica de SST continua sendo verificada no fluxo de atendimento.

## Orientações no Fluxo guiado de Locação

Abra **Operação → Fluxo guiado → Orientações de locação**. Busque pelo assunto ou selecione uma categoria. Abra o tópico para ler os passos e seguir à tela. A filial, as permissões e os módulos habilitados definem quais orientações estão disponíveis. As etapas e as operações recentes continuam no início da página.

A análise L-12 identifica os títulos e as descrições dos tópicos da Biblioteca. A captura registra o pedido de WhatsApp sobre a biblioteca, e o comparativo usa os tópicos registrados na análise. Os passos e os atalhos abaixo seguem as telas do Tonni. [Análise da Biblioteca do LocAki](../Sistemas/Analises/locacao-de-equipamentos/locaki/analise.md#l-12-biblioteca)

| Tópico observado na Biblioteca | Orientação no Tonni | Fluxo relacionado |
|---|---|---|
| Novo aluguel | Abrir uma locação | Cliente, obra, acervo, período, valores, prévia e confirmação na abertura. |
| Recebimento dos equipamentos | Registrar a devolução de equipamentos | Seleção das unidades, prévia, registro do retorno e acesso à vistoria. |
| Renovação | Prorrogar o contrato | Alteração da reserva e do calendário após conferência do prazo, do valor e de conflitos. |
| Baixa de pagamento | Registrar baixa de um recebimento | Prévia, baixa por parcela, saldo e recibo. |
| Receber em partes | Receber uma cobrança em partes | Baixas parciais e parcelamento antes do primeiro pagamento. |
| Contrato e recibo | Obter contrato e recibos em PDF | Documento da etapa do contrato, recibo de devolução e recibo por baixa. |
| Orçamento convertido | Converter orçamento aprovado em reserva | Aceite, prévia, reserva e contrato pela operação de origem. |
| Equipamento | Cadastrar um equipamento | Cadastro patrimonial e tarifa por período, com vigência. |
| Cliente | Cadastrar cliente e contatos | Contato e endereço na filial. A solicitação de nota fica no orçamento ou na locação. |
| Agendamento de entrega | Agendar e confirmar entrega | Agenda da obra, prévia de saída e confirmação com responsável e evidência. |
| Retorno antecipado | Registrar devolução antes do prazo | Comparação com o prazo original e ajuste justificado no acerto. |
| Retorno parcial | Receber somente parte dos equipamentos | Vistoria das recebidas e saldo das demais unidades. |
| Assinatura Premium | Consultar plano e faturas | Meu plano e carteira de faturas da matriz, com Pix quando habilitado na emissão. |
| Novo lembrete | Criar um lembrete | Programação por cliente, contrato ou cobrança e prévia do canal. |
| Despesa | Lançar despesa ou conta a pagar | Lançamento de caixa para despesa realizada e título para obrigação a vencer. |
| Fechamento do dia | Conferir o fechamento do dia | Movimentos e confirmações operacionais da filial no período. |
| Relatórios | Encontrar relatórios de locação | Receita, DRE, inadimplência e histórico conforme as permissões. |
| WhatsApp da empresa | Conferir o canal de WhatsApp | Estado do canal e envio por lembrete. O transporte depende da configuração do ambiente. |
| Novo vencimento | Ajustar a data de vencimento | Prorrogação do contrato ou alteração da cobrança antes da primeira baixa. |
| Cancelamento | Cancelar antes da saída | Cancelamento de reserva ou de contrato, com motivo e liberação do acervo. |
| Desconto ou valor a receber | Aplicar desconto ou ajuste de valor | Desconto durante a contratação ou crédito justificado no acerto. |
| Estorno de pagamento | Estornar uma baixa registrada | Retorno do saldo com recibo original e motivo no histórico. |
| Documentos do cliente | Anexar documentos do cliente | Arquivo privado associado ao cliente ou contrato. |
| Horário dos avisos | Programar a hora dos avisos de vencimento | **Avisos diários de vencimento** configura o horário da filial, os tipos de vencimento e o canal. O horário individual continua disponível nos lembretes. |
| Equipamento em manutenção | Encaminhar equipamento à manutenção | Entrada, bloqueio na disponibilidade e liberação após o serviço. |
| Exclusão da conta | Solicitar ou desistir do encerramento da conta | O administrador da matriz registra o pedido, acompanha o prazo de 30 dias e pode desistir pela mesma tela. O encerramento retira o acesso à empresa e às suas filiais em Locação. |

### Encerramento da conta em Locação

Em **Ajustes → Encerramento da conta**, o administrador da matriz confere a empresa e digita **ENCERRAR**. A tela confirma o pedido e exibe o prazo no horário de Brasília. Use **Desistir do encerramento** na mesma tela durante os 30 dias. O histórico registra o pedido e a desistência. Depois do prazo, a fila encerra o acesso à empresa e às suas filiais, tira o catálogo público do ar e impede novas faturas do plano. Os registros operacionais e financeiros são preservados. [Operação e API](operacao.md#encerramento-da-conta-de-locação)

## Carteira de clientes em Locação

Em **Clientes**, busque por nome, CPF/CNPJ, telefone ou e-mail e filtre por situação. A busca de telefone aceita a máscara ou pelo menos quatro dígitos. Os cartões **Total de clientes**, **Com locação ativa**, **Sem telefone** e **Cadastrados no mês** aplicam o recorte à lista e conservam a busca e a situação. Uma ficha com várias locações conta uma vez. A locação entra no indicador após a saída confirmada e permanece enquanto há unidades a devolver. A consulta exige Operações para esse indicador e o técnico vê apenas as ordens atribuídas a ele.

A lista usa os contatos e endereços ativos da filial. Um telefone válido informado no contato de referência também pode aparecer na carteira. A coluna **Cidade/UF** usa o endereço estruturado, com preferência pelo que tem UF informada. **Cadastrados no mês** usa a data do primeiro vínculo com a filial, quando conhecida.

**Cadastrar cliente** e **Editar** abrem a mesma página. Ao salvar ou cancelar, a ficha ou a lista retorna à busca, à situação, ao indicador e à página de origem. Use **Contatos da filial** e **Endereços da filial** na ficha para gerenciar esses dados. Arquivar e restaurar também preservam os filtros da lista.

## Acervo, disponibilidade e manutenção em Locação

Em **Acervo de equipamentos**, abra **Novo equipamento** para informar nome, categoria, código patrimonial, quantidade e, se desejar, foto e observações. Para cadastrar até 25 unidades de uma vez, preencha o primeiro código e informe os demais, um por linha. Cada ficha recebe um código único na filial e representa uma unidade. **Editar equipamento** abre o mesmo formulário com o patrimônio preservado. A foto fica disponível internamente e pode ser substituída ou removida da ficha.

O administrador com permissão de Financeiro pode informar o valor por unidade para avaria e limpeza adicional. Deixe o campo em branco ou informe zero quando não houver valor. A confirmação da etapa de contrato preserva os valores vigentes por patrimônio. O PDF do contrato mostra esses valores. Edições no acervo valem para novos contratos.

Filtre o acervo por nome, código, categoria, situação operacional ou arquivamento. A situação vem da reserva, da retirada, do retorno, da vistoria e da manutenção. O histórico abre as ordens e manutenções autorizadas. A ficha também liga à compra de origem, à tarifa e à disponibilidade. Ao preparar uma nova publicação no catálogo público pelo acervo, a categoria vem preenchida e pode ser ajustada para a apresentação comercial.

Abra **Disponibilidade e calendário** em **Acervo e disponibilidade** ou na ficha de um equipamento. Informe código, nome ou categoria, filial, data inicial, data de devolução e quantidade. O calendário mostra as unidades livres em cada dia e o total que pode ser reservado durante todo o período. Uma nova reserva pode começar na data de devolução da anterior quando o equipamento estiver livre.

Em **Ver conflitos**, confira as reservas, os prazos vencidos com liberação pendente e os bloqueios de manutenção. Abra a ficha da reserva se você estiver autorizado. Ao selecionar outra filial, o calendário consulta apenas o acervo dessa filial. Use **Trocar filial em uso** para abrir as fichas relacionadas.

Em **Manutenção de equipamentos**, busque por código, equipamento ou motivo e filtre pela data de entrada. **Abertas** reúne as agendadas, **Em andamento** as iniciadas e **Concluídas** as liberadas. **Total** inclui as canceladas, que podem ser consultadas pelo seletor de situação. Os indicadores preservam o recorte e abrangem todos os resultados da busca.

O administrador pode cadastrar ou editar uma manutenção pela lista ou pelo acervo usando o mesmo formulário. Informe a entrada, o motivo, o responsável e, se disponível, a previsão. Uma vistoria pode encaminhar códigos da reserva à manutenção. A manutenção bloqueia o equipamento a partir da entrada. Em **Prévia de liberação**, confira a data e registre o resultado do serviço para liberar o bloqueio. Um agendamento futuro pode ser cancelado com motivo. A ficha indica as reservas que coincidem com o bloqueio.

## Tabela de preços e orçamentos em Locação

Em **Tabela de preços por período**, informe o equipamento, o início da vigência e as tarifas disponíveis. A diária cobre um dia, a semana cobre sete, a quinzena cobre quinze e o mês cobre trinta. **Prévia de tarifa** mostra a combinação de menor valor que cobre os dias solicitados e quantos dias os pacotes cobrem. O orçamento consulta a tarifa vigente na data inicial de cada equipamento.

Em **Orçamentos de locação**, informe cliente, obra, equipamentos e datas. Cada código individual conta como uma unidade. O campo de frete aceita o valor da entrega. Em branco, usa a maior taxa sugerida entre os equipamentos da entrega. O desconto aceita reais ou percentual e incide sobre a locação. A ficha e o PDF exibem os valores preservados, a composição das tarifas e a solicitação de nota fiscal.

Use **Registrar aprovação** para informar quem respondeu pelo cliente. **Prévia de conversão em reserva** mostra os conflitos do período. A confirmação confere novamente a disponibilidade e cria a reserva na operação quando as etapas estão liberadas. A operação mostra eventuais aprovações internas pendentes. A ficha do orçamento abre a reserva registrada e mantém o valor aprovado mesmo após atualização da tabela de preços.

## Carteira de locações e orçamentos

Abra **Locações e orçamentos** em **Orçamentos e reservas**. Busque pelo nome do cliente, CPF/CNPJ, título ou protocolo. Informe as datas para listar contratos ou propostas cujo período cruza o recorte. A data final do contrato está incluída na busca. **Limpar filtros** volta à lista da filial.

**Locadas** conta as retiradas confirmadas com unidades a devolver. **Devoluções hoje** e **Atrasadas** usam a data de devolução vigente, incluindo prorrogações. A devolução parcial reduz o saldo. Após devolver todas as unidades, a locação sai dos indicadores e fica identificada na lista geral, mesmo antes da vistoria ou do acerto.

Abra o código da locação para seguir na operação. **Nova locação** usa o mesmo formulário de página inteira da edição. Com a permissão Financeiro, a carteira também abre os orçamentos em andamento. Quando o contrato é registrado, a carteira passa a mostrar a locação correspondente. O técnico consulta apenas os contratos atribuídos a ele e os orçamentos autorizados na carteira comercial.

## Carteira de reservas de Locação

Em **Reservas de equipamentos**, procure por cliente, código, equipamento ou situação. Cadastre uma reserva avulsa com o valor acordado ou use **Preparar reserva e validade** no orçamento aprovado. No calendário, **Preparar reserva** preenche o equipamento e as datas consultadas. A quantidade corresponde ao número de códigos individuais selecionados.

**Ver disponibilidade** detalha a concorrência por equipamento e abre a ficha concorrente quando você tem permissão. O rascunho permite conferir o cenário. **Bloquear até a validade** ocupa as unidades até o fim da data indicada, no horário de Brasília. A validade pode ir de hoje até o início da locação. Após o vencimento, uma nova consulta mostra a disponibilidade atual. **Confirmar reserva** revalida os conflitos, cria ou usa a operação e abre a etapa de contrato depois das aprovações aplicáveis.

O administrador pode abrir a **Prévia de cancelamento** antes de registrar o contrato. A prévia mostra quantas unidades serão liberadas. O cancelamento exige motivo, registra o responsável e arquiva a operação vinculada. A ficha preserva as datas, os equipamentos e a decisão.

## Prorrogações e cancelamentos de Locação

Depois de registrar o contrato, acesse **Prorrogações e cancelamentos** ou abra **Nova alteração** na etapa do contrato. Selecione o tipo e informe o motivo. Na prorrogação, informe a nova data e o acréscimo acordado, inclusive zero se o período adicional for concedido sem cobrança. A prévia mostra as datas, os valores previstos e os conflitos do período adicional. Salve o rascunho, revise e confirme no detalhe. Uma alteração pendente pode ser editada ou arquivada e restaurada.

Ao confirmar uma prorrogação, a reserva, a etapa do contrato e o calendário passam a mostrar a nova data. O acerto financeiro soma os acréscimos confirmados ao valor original. O cancelamento confirmado antes da retirada ou entrega libera as unidades e arquiva a operação. Se a retirada já tiver sido registrada, siga pela devolução. O histórico do contrato apresenta o motivo, o responsável, a data, a hora e o efeito de cada alteração confirmada.

## Catálogo público de Locação

Abra **Catálogo público de locação** e configure os equipamentos da filial. Informe a categoria, o texto de apresentação e, se aplicável, um canal comercial. Marque os equipamentos que podem aparecer. Em **Prévia da página própria**, confira os cards, a diária vigente e a situação do acervo. **Publicar catálogo** habilita o endereço da filial. **Retirar do ar** desativa esse endereço e preserva as solicitações recebidas. Arquivar uma ficha também a oculta. Para voltar a exibi-la, restaure a ficha e marque **Visível no catálogo**.

Em **Meu site**, configure as cores, a frase principal, o texto de apoio, a foto do banner, a página **Sobre nós** e os contatos de WhatsApp, Instagram e Facebook. **Salvar página** guarda um rascunho da filial. Abra **Prévia da página** para conferir a apresentação. Com pelo menos um equipamento ativo e visível, use **Colocar meu site no ar** ou **Publicar alterações**. O endereço pode ser copiado e permanece o mesmo nas publicações seguintes. **Retirar do ar** desativa também a página Sobre nós e o acesso público à foto.

O visitante seleciona um equipamento e informa o período, nome, telefone e local da obra ou de uso. A prévia consulta a tarifa e a disponibilidade nas datas escolhidas. Ao enviar, o visitante recebe um protocolo. Em **Solicitações do catálogo**, selecione um cliente ativo da filial e confira a prévia do orçamento, incluindo a entrega. Gere o rascunho na carteira de orçamentos ou registre o motivo da recusa. A disponibilidade fica comprometida após a confirmação da reserva.

## Ajustes e categorias do acervo de Locação

O menu **Ajustes** reúne perfil, segurança da conta e atalhos administrativos de acordo com as permissões da filial. Quem tem acesso à administração da empresa também encontra os modelos de documentos, as regras de aprovação e a apresentação do segmento.

Abra **Ajustes → Categorias do acervo** para cadastrar uma categoria com nome e descrição. A ficha mostra a quantidade de equipamentos vinculados e abre o acervo filtrado. Alterar o nome atualiza o acervo e a pesquisa de disponibilidade, preservando os equipamentos associados. Arquivar retira a categoria das sugestões para novos equipamentos. As fichas já vinculadas podem conservar a categoria em uma edição. Restaurar a categoria volta a oferecê-la no cadastro. Digitar uma categoria nova diretamente na ficha de equipamento continua disponível para quem tem acesso a Operações.

Em **Ajustes → Locais e galpões**, cadastre o nome e o endereço operacional da filial e indique os usos permitidos. A retirada em loja e a devolução oferecem apenas os locais ativos da própria filial habilitados para a etapa. A entrega na obra usa o endereço da agenda. O campo é opcional para permitir registros quando o local ainda não foi cadastrado. A prévia e o histórico da etapa mostram o endereço escolhido. O comprovante conserva esse endereço mesmo após uma edição ou o arquivamento do local.

Em **Ajustes → Categorias financeiras**, o administrador com Financeiro cadastra categorias de receita ou despesa da filial. Em **Novo lançamento**, selecione uma categoria compatível com o tipo de entrada ou saída. As categorias padrão continuam disponíveis e os recebimentos e pagamentos de títulos usam a classificação de origem. A ficha da categoria abre o extrato filtrado. Arquivar a categoria impede novos usos e conserva o acesso aos lançamentos anteriores. O extrato mantém o nome registrado no movimento. A composição da receita e o DRE agrupam os valores vinculados ao mesmo cadastro pelo nome atual da categoria.

Em **Ajustes → Encargos financeiros**, o administrador com Financeiro informa a multa percentual e os juros mensais da filial. Zero desativa o encargo para os próximos títulos. Cada cobrança nova guarda os percentuais vigentes na emissão. Abra a ficha em **Parcelas e recebimentos** para conferir o saldo principal, a multa, os juros e o total atualizado. Em **Registrar recebimento**, informe a data e o valor e use **Prévia de baixa** para conferir a distribuição entre multa, juros e principal. O histórico e o recibo mostram os valores registrados. Os estornos devolvem cada componente ao saldo. O relatório de inadimplência separa o principal e os encargos por faixa de atraso.

## Google Calendar em Locação

Em **Ajustes → Google Calendar**, o administrador com Operações confere o calendário autorizado para a filial. **Ativar sincronização** inclui as locações confirmadas em andamento e futuras, os prazos de devolução e as entregas agendadas. As alterações seguintes entram na fila ao gravar a operação.

O período da locação aparece como evento de dia inteiro, a devolução prevista como um evento na data do prazo e a entrega no horário programado. Prorrogar altera as datas existentes. Cancelar retira os eventos vinculados. Após a devolução total, o compromisso passa a mostrar a data em que a devolução foi concluída.

Use **Sincronizar agora** para conferir novamente a agenda e tentar sincronizar as alterações pendentes. Em **Tarefas recentes** aparecem as situações, datas e tentativas. **Pausar sincronização** suspende os envios e conserva os eventos que já estão no Google Calendar. A reativação confere também os eventos já enviados.

## Meu plano de Locação

No contexto da matriz, abra **Ajustes → Meu plano** com uma conta administradora com acesso a Financeiro. A tela apresenta a vigência do plano da empresa, a fatura em aberto com vencimento mais próximo e a carteira de faturas. Busque pelo protocolo ou pelo plano e filtre pela situação.

Abra a fatura para conferir competência, vencimento, valor total, saldo e pagamentos registrados. Se a fatura tiver saldo e Pix habilitado na emissão, use o código QR ou **Copiar código Pix**. Um pagamento parcial atualiza o saldo do código. Na quitação ou no cancelamento, a ficha conserva o histórico. Os estornos continuam visíveis com a data e o motivo. O faturamento Tonni registra as confirmações após a conciliação.

## Módulos de Locação

Em **Ajustes → Módulos**, o administrador com acesso à matriz e à filial atual pode ativar ou desativar Catálogo público e Meu site, Compras do acervo, Lembretes e documentos, Importações por CSV e Relatórios agendados. Cada filial tem sua própria configuração. Todos começam ativos. A tela mostra a situação e os atalhos para resolver pendências.

Retire o catálogo do ar e trate as solicitações abertas antes de desativá-lo. Conclua ou cancele compras e lembretes pendentes e pause os relatórios que têm envio programado. A desativação retira os atalhos e bloqueia o uso por endereço direto. A reativação devolve o acesso aos registros existentes. Para republicar o catálogo ou retomar agendamentos pausados, use as ações das fichas correspondentes.

## Importações por CSV em Locação

Abra **Ajustes → Importações por CSV** ou **Importar CSV** na lista de equipamentos, clientes ou fornecedores. Selecione o tipo e baixe o modelo. Envie um CSV em UTF-8 com até 200 linhas de dados e 1 MB. Cada linha de equipamento representa um patrimônio. Preencha **Patrimônio**, **Nome** e **Categoria** e, se desejar, **Observações**. Mantenha zeros à esquerda do patrimônio como texto. Em clientes, **Nome** e **Endereço** são obrigatórios. **Documento**, **Contato** e **E-mail** são opcionais. Para fornecedores, informe o **Nome** e complete os demais campos do modelo conforme os dados disponíveis.

**Verificar arquivo** mostra a ação e os erros de cada linha. Corrija todos os erros e gere nova prévia antes de confirmar. Equipamentos são identificados por patrimônio na filial. Clientes e fornecedores são identificados por CPF/CNPJ. Quando o documento está vazio, o nome identifica os cadastros sem documento. Um cliente da empresa pode ser vinculado à filial com os dados locais da planilha. Fichas já vinculadas mantêm os dados de origem. Cadastros arquivados precisam ser restaurados na carteira antes de importar. **Histórico de importações** conserva protocolo, responsável, data, totais e acesso à ficha de cada linha.

## Agenda de entregas e saídas de Locação

Abra **Agendar entrega na obra** no contrato ou use a agenda. Informe o endereço, a data, o horário e o responsável. O contrato mantém os equipamentos vinculados à reserva e o responsável recebe a operação na fila de campo. É possível reagendar ou cancelar um compromisso antes da confirmação. Cancelar apenas o agendamento conserva a reserva. Cancelar o contrato torna indisponível o compromisso e libera a reserva.

Em **Entregas e retiradas > Retiradas e saídas**, busque por cliente, CPF/CNPJ, código da locação, produto ou patrimônio. Filtre por tipo e período. A lista usa a data da agenda ou o início da reserva para saídas pendentes. Para saídas despachadas, o período usa a data confirmada no registro. **Atrasados** mostra os pendentes cuja data prevista é anterior a hoje. Cada indicador mantém a busca, o período e o tipo. O técnico vê somente as ordens atribuídas a ele.

Abra o código da locação para conferir o tipo e os equipamentos e informar a data e quem recebeu. A **Prévia de saída** confere a disponibilidade nas datas. No registro, anexe a foto ou o comprovante quando aplicável. A agenda mostra a entrega concluída, o comprovante anexado, a emissão do PDF e o acesso à devolução. A devolução valida sua data em relação à saída registrada.

## Devoluções, vistorias e ajustes de Locação

Em **Devoluções de equipamentos**, busque por cliente, CPF/CNPJ, código, produto ou patrimônio. Os indicadores contam locações. **Pendentes** reúne os contratos com unidades a devolver. **Recebidos hoje** lista as locações com pelo menos uma devolução confirmada na data e mostra a quantidade recebida hoje. **Vencidos ou previstos para hoje** reúne os saldos com prazo até a data de hoje. A devolução parcial pode aparecer em mais de um recorte.

O período usa o prazo vigente para as pendências e a data de recebimento para o histórico. A prorrogação altera o prazo considerado. O saldo considera todas as devoluções confirmadas, incluindo as registradas apenas por quantidade. A lista preserva a filial e a atribuição do técnico.

Abra o código da locação, selecione os códigos das unidades recebidas, informe a data e confira a prévia. A tela calcula a quantidade, identifica a devolução parcial ou total e compara a data ao prazo contratual. Cada registro pode emitir um recibo. Use **Vistoriar unidades devolvidas** para conferir o que já chegou enquanto as demais unidades continuam em locação.

Em **Vistorias, avarias e atraso**, selecione a unidade e registre **Adequada** ou **Avariada**, destino, observações e, quando aplicável, foto. Uma avaria exige observação e encaminhamento para manutenção. Marque **Limpeza adicional necessária** se houver esse serviço e descreva o motivo nas observações. Uma unidade liberada volta ao acervo. A ficha mostra a devolução de origem, o termo individual e, quando houver, a manutenção vinculada. Em uma devolução antiga que registrava apenas a quantidade, o formulário permite identificar a unidade e selecionar o registro original.

Em **Acerto financeiro**, a prévia discrimina as indenizações por patrimônio e mostra o total de avaria e limpeza, junto com o valor da locação, prorrogações e ajuste manual. Confira a prévia e marque **Confirmar as indenizações da vistoria** quando houver valores adicionais. O ajuste manual continua disponível e exige justificativa, inclusive para conceder um desconto. Ao concluir, o histórico e a cobrança vinculada preservam o total confirmado.

No **Acerto financeiro**, confira as unidades, os prazos e as destinações. O campo **Ajuste de devolução (R$)** aceita acréscimo ou crédito em centavos e exige justificativa para valores diferentes de zero. O valor contratado fica preservado no histórico.

## Parcelas e recebimentos de Locação

Use **Prévia do acerto** para conferir valor original, prorrogações, ajuste de devolução e total. Informe o vencimento e, se conhecido, o meio previsto. O vencimento em branco usa a data do acerto. **Concluir acerto** cria a cobrança quando há saldo e exibe o atalho para a ficha. Em acertos anteriores, **Gerar conta a receber desta ordem** reaproveita o valor final e a data histórica. O link na cobrança abre o acerto de origem.

Filtre por protocolo, cliente, contrato, situação e vencimento. **Nova cobrança** e **Editar cobrança** usam o mesmo formulário para registros avulsos. Em **Parcelar cobrança**, ajuste o vencimento ou divida o saldo antes da primeira baixa. As parcelas precisam somar o valor da cobrança. Selecione a parcela, informe data, valor e meio e confira a prévia da baixa. Cada baixa tem recibo em PDF. **Registrar estorno** pede o motivo e devolve o valor ao saldo. A ficha mantém o recibo original identificado como estornado.

## Despesas, caixa e resultado de Locação

Em **Despesas, caixa e resultado**, filtre o extrato por data, tipo, categoria ou busca. Para uma entrada ou despesa avulsa já realizada, use **Novo lançamento**, indique data e valor e confira a prévia. Uma despesa pode indicar o fornecedor da filial e sua categoria. O mesmo formulário permite editar um lançamento em competência aberta. O cancelamento exige motivo e a ficha permite restauração.

Para uma obrigação a vencer, cadastre uma **Conta a pagar** com fornecedor, emissão e parcelas. Registre o pagamento na parcela correspondente. O pagamento ou seu estorno se refletem no caixa. O **Resultado por competência** usa a emissão dos títulos e a data dos movimentos avulsos. A **Previsão** usa os saldos em aberto e os vencimentos. As parcelas vencidas também aparecem em **Inadimplência**.

Em **Contas de caixa**, consulte os saldos da filial, abra o extrato de uma conta e, como administrador com Financeiro, cadastre, edite, arquive ou restaure uma conta. Cadastro e edição usam os campos **Nome da conta** e **Tipo de conta** no mesmo formulário. A Conta principal reúne os movimentos sem conta indicada, inclusive os registros anteriores à migração.

Na entrada ou despesa avulsa, na baixa a receber e no pagamento, selecione uma conta ativa. O extrato, o CSV e o PDF preservam o recorte por conta. O estorno mantém a conta do movimento original. Contas arquivadas continuam disponíveis para consulta, com saldo e histórico, e ficam fora da lista de novos movimentos. O resultado por competência e o fechamento mensal continuam consolidados por filial.

Use **Fechamento de hoje** para conferir o extrato do dia e as confirmações de locação, devoluções e cancelamentos registrados na filial. Selecione outro dia pelas datas ou use os atalhos anterior e seguinte. O **Fechamento mensal** guarda o retrato do extrato da competência confirmada. O administrador pode reabrir o último mês ativo com motivo. Os filtros do extrato são preservados no CSV e no PDF.

## Relatórios de locação

Em **Ajustes → Relatórios agendados**, ou em **Agendar relatório** na visão atual, escolha o relatório, o destinatário e o formato PDF ou CSV. Informe a frequência e o horário de Brasília. Para o envio semanal, escolha o dia da semana. Para o mensal, escolha o dia do mês. Em meses mais curtos, o envio ocorre no último dia. O recorte é o dia anterior, os sete dias anteriores ou o mês anterior à execução programada. O histórico de equipamento usa o patrimônio selecionado e o relatório de locações aceita o filtro de situação.

**Prévia do agendamento** mostra a data do próximo envio e o período. A lista permite cadastrar, editar, pausar e retomar. O histórico registra a situação, as tentativas e o horário de envio de cada execução. Os destinatários são administradores da filial com e-mail verificado e permissão para a visão. Os valores opcionais, como o caixa do **Relatório semanal gerencial**, exigem acesso financeiro do responsável e do destinatário. Uma mudança no e-mail verificado exige a revisão do agendamento.

Abra **Relatórios de locação** em Operação ou pela página de indicadores. **Buscar relatório** e **Categoria dos relatórios** ajudam a encontrar as visões que seu perfil pode abrir. Nos relatórios por período, escolha as datas ou navegue pelos meses. A consulta usa a filial em uso e aceita até 366 dias. As visões aparecem conforme as permissões de Relatórios, Financeiro e Operações.

Use a estrela ao lado do nome para adicionar ou remover um relatório dos favoritos. Em **Exibir relatórios**, selecione **Somente favoritos** e combine a opção com busca ou categoria. A seleção de estrelas é pessoal e fica salva na filial em uso.

- **Receita** mostra a origem dos valores por competência e as baixas líquidas pelo dia do recebimento ou do estorno. **DRE gerencial** mostra a receita líquida, os custos diretos, o resultado e a margem bruta, o EBITDA e o resultado líquido. **Composição por origem** detalha os agrupamentos e **Conciliação com as origens** explica a diferença para o saldo de competência de **Despesas, caixa e resultado**. Apenas a parte recebida para incorporação ao acervo aparece como investimento.
- Use **Classificação no DRE** nas categorias financeiras para classificar entradas e saídas avulsas. Mudar a classificação também afeta os lançamentos anteriores vinculados à categoria. Em **Contas a pagar**, o administrador financeiro pode classificar o título, inclusive depois de uma baixa, sem alterar o pagamento. Uma compra vinculada usa essa classificação apenas para o valor que ficou fora do acervo. O DRE sinaliza despesas a classificar.
- No DRE, abra **Ajustes por competência** para registrar depreciação ou amortização como custo direto ou despesa operacional. Cadastro e edição usam o mesmo formulário com data, tipo, classificação, valor e descrição. Consulte o ajuste pelo protocolo e arquive ou restaure quando necessário. Os ajustes afetam o DRE sem gerar movimento de caixa.
- **Inadimplência** reúne parcelas vencidas ainda em aberto por faixa de atraso, com filtro pelo vencimento e atalho para abrir a lista de parcelas da filial.
- **Locações por período** inclui reservas cuja ocupação cruza o recorte. O filtro de situação usa o estado atual da reserva. O código abre a ficha e o valor combinado requer Financeiro. O técnico vê reservas de sua autoria sem ordem e as ordens atribuídas a ele.
- **Histórico do equipamento** aceita item ativo ou arquivado. Mostra as reservas, a data registrada da devolução, a vistoria, as ordens antigas com código patrimonial correspondente e as manutenções. Abra também pela ficha de acervo.
- **Indicadores da filial** reúne ordens abertas, prazos, conclusões e pendências. Faturamento e recebimento líquido exigem Financeiro. Use os **Indicadores gerais** para consultar as filiais autorizadas em conjunto.
- **Extrato financeiro** mostra o saldo e as movimentações, com filtros por busca, tipo de movimento, categoria e conta. O atalho **Agendar extrato** leva os filtros da tela de caixa ao formulário.
- **Parcelas e recebimentos** e **Contas a pagar** usam o vencimento para selecionar as parcelas do período. Permitem filtrar por busca e situação. A carteira a receber também permite selecionar o cliente. Os atalhos das duas carteiras levam os filtros ao formulário de agendamento.
- **Locações iniciadas** usa a data da retirada ou entrega confirmada. O protocolo abre a ordem. **Produtos mais locados** agrupa as unidades entregues pelo nome e pela categoria atuais do acervo. Com permissão financeira, mostra o subtotal orçado e a receita líquida atribuída às ordens desse ranking. A receita usa as baixas e os estornos do mesmo recorte.
- **Ocupação da frota** mostra a posição atual do acervo ativo por produto. Unidades que já voltaram saem da ocupação. Quando um recebimento antigo sem patrimônio deixa mais de um produto possível, a coluna **A conferir** indica a quantidade e o percentual fica em aberto. A visão pode ser consultada e exportada pelo administrador com Relatórios e Operações.
- **Tempo médio de locação** usa os dias corridos entre a saída e a devolução de cada unidade recebida no período. As devoluções cuja categoria ficou indeterminada aparecem fora da média. **Atrasos de devolução** usa o vencimento no período e separa unidades pendentes, devolvidas com atraso e casos a conferir. A linha abre a ordem. As duas visões permitem agendamento.
- **Consolidado financeiro** compara receita, despesa e resultado por competência e pelo caixa efetivo. Mostra o saldo inicial, a variação e o saldo final da filial.
- **Receitas detalhadas** mostra cada baixa, estorno e entrada avulsa pela data efetiva. Use a busca e os filtros de cliente, conta, tipo de movimento e categoria. O relatório discrimina principal, multa e juros e abre a cobrança ou o lançamento. **Despesas detalhadas** lista parcelas pelo vencimento, com fornecedor, compra de origem, situação, valor pago e saldo. As saídas avulsas aparecem pela data do lançamento. O filtro de situação vale para as parcelas.
- **Fluxo de caixa projetado** parte do saldo atual da filial e apresenta semanas com os próximos vencimentos para 30, 60 ou 90 dias. As parcelas vencidas estão em quadro próprio. O horizonte usa o principal a receber e o saldo a pagar. A projeção é consultada e exportada sob demanda.
- **Fechamento mensal** lista as revisões gravadas nas competências do período e abre a ficha de cada fechamento. A rotina de confirmar ou reabrir continua disponível pelo atalho. O consolidado, receitas, despesas e histórico mensal podem ser agendados.
- **Clientes mais ativos** ordena os clientes pela quantidade de ordens com saída confirmada no período. O técnico vê apenas as ordens atribuídas. **Clientes inativos** localiza clientes com cadastro ativo, pelo menos uma saída antes do período e nenhuma nova saída até a data de referência. Essa lista exige administrador com Relatórios e Operações.
- **Receita por cliente** soma as baixas e os estornos pela data do movimento. O ticket médio usa as cobranças cuja receita líquida foi positiva no período. A **Curva ABC de clientes** classifica pela receita líquida positiva. A inclui o grupo que alcança 80%, B segue até 95% e C reúne os demais. Empates ficam na mesma classe. A busca e a seleção de classe preservam a posição e a participação no total da filial. As quatro visões aceitam agendamento e o link da ficha exige permissão de Clientes.
- **Receita por produto** e **Receita por categoria de produto** distribuem as baixas e os estornos conforme os valores do orçamento aprovado e a identificação do acervo no acerto. Frete, encargos, entradas avulsas e valores sem base suficiente aparecem em linhas separadas. Se apenas a categoria estiver identificada, a respectiva receita aparece na visão por categoria. A busca preserva os totais de conciliação da filial. As duas visões aceitam exportação e agendamento.
- **Relatório semanal gerencial** abre na última semana completa de segunda a domingo. Escolha as datas ou use os atalhos de semana. O relatório conta retiradas ou entregas confirmadas, devoluções recebidas e respectivas unidades. O técnico consulta as ordens atribuídas. O administrador com Financeiro também vê receitas líquidas, despesas líquidas e resultado de caixa por semana. Ao agendar pela visão, o formulário sugere o envio semanal na segunda-feira.

Os botões de CSV e PDF preservam o recorte e as permissões aplicados na tela. Cada tabela exporta até 1.500 registros por consulta. Para exportar volumes maiores, reduza o período. A API em `/locacao/api/v1/relatorios/locacao` aplica as mesmas regras e a consulta e a exportação são auditadas.

## Compras e fornecedores de Locação

Use **Fornecedores** para cadastrar, pesquisar, editar, arquivar e restaurar fornecedores da filial. Os indicadores **Total**, **Ativos**, **Inativos** e **Com ordem de compra aberta** acompanham a busca. Selecione um indicador para filtrar a lista. Cada fornecedor conta uma vez quando tem uma compra confirmada aguardando recebimento ou recebida parcialmente. O indicador de compras exige Operações e Financeiro na filial.

A ficha abre as compras do fornecedor e, quando houver, as **Ordens de compra abertas** no recorte **Em aberto**. **Nova compra** abre o formulário com o fornecedor selecionado. Encerre ou cancele as compras pendentes e os rascunhos vinculados antes de arquivar o fornecedor.

Na carteira de compras, **Total**, **Rascunhos**, **Em aberto** e **Recebidas** usam a busca, o fornecedor e as datas do pedido antes de aplicar a situação e a paginação. Cada indicador abre a lista correspondente. **Total** inclui as canceladas. **Em aberto** inclui as compras aguardando recebimento e as recebidas parcialmente com saldo pendente. **Recebidas** inclui as compras integralmente recebidas e as parcialmente recebidas com saldo encerrado. O seletor de situação também permite consultar cada estado individual. **Limpar filtros** volta à carteira completa da filial.

Em **Compras e fornecedores**, informe o vencimento, a referência e os itens com quantidade e preço unitário. Marque **Cadastrar equipamentos no acervo ao receber** nos itens que representam unidades de locação. Use a prévia para conferir o total, salve o rascunho e confirme o pedido. **Registrar recebimento** identifica a data, a quantidade, o documento e os códigos individuais quando o item entra no acervo. A ficha de cada equipamento abre a compra e o recebimento que o originaram.

Para concluir com entrega parcial, registre o que chegou e use **Encerrar saldo restante** com motivo. O histórico guarda o que foi recebido e o saldo que deixou de ser esperado. A ficha oferece **Gerar conta a pagar** pelo valor recebido em uma compra concluída com saldo financeiro. A conta conserva a origem e aparece no caixa quando sua baixa é registrada.

## Lembretes e documentos de Locação

Na lista de **Lembretes e documentos**, filtre por busca, situação, canal e data programada no horário de Brasília. **Total** reúne os avisos do recorte. **Enviados** inclui os avisos que foram concluídos depois da confirmação de envio. **Pendentes** reúne os programados e os disponíveis no painel. **Com falha** reúne os avisos com falha definitiva na fila atual. **Histórico** abre os envios e os avisos encerrados ou com falha. **Atualizar** preserva os filtros.

A ficha mostra as tentativas e a situação da programação atual. O histórico recente conserva alterações, confirmações, cancelamentos, conclusões e falhas definitivas, inclusive após reagendar. Em **Configuração de canais**, o administrador consulta a disponibilidade informada pelo servidor da filial.

Em **Lembretes e documentos**, escolha **Novo lembrete** e informe assunto, data, horário de Brasília, canal e cliente ou contrato. Use **Carregar vínculos** para selecionar um contato ou documento da origem. A ficha de cobrança em aberto também permite iniciar um lembrete com o vínculo preenchido. A prévia exibe o destinatário quando o canal usa e-mail ou WhatsApp. O aviso de **Painel** aparece em **Notificações** no horário agendado. A ficha registra conclusão, cancelamento ou situação do envio.

Em **Lembretes e documentos → Avisos diários de vencimento**, defina o horário de Brasília, escolha se a filial acompanha o fim de locações, o vencimento de parcelas ou ambos e selecione o canal. Ao ativar a regra, consulte a próxima conferência e os totais da última. Os avisos gerados aparecem no histórico e trazem a origem **Programação diária de vencimentos**. Quando falta um destinatário válido ou o canal externo está indisponível, o aviso aparece em **Notificações** para quem pode consultá-lo. Para identificar o destino automático de WhatsApp entre vários contatos, selecione WhatsApp em **Canal preferido** na ficha de um deles. Use a mesma tela de avisos para pausar a programação.

Em **Documentos**, filtre por título, cliente ou contrato. A biblioteca apresenta os PDFs emitidos nos contratos e os arquivos anexados pela filial. Use **Anexar documento** para enviar PDF, PNG, JPEG ou WebP de até 3 MB. O título pode ser editado. O histórico mantém o arquivo e os vínculos. Conclua ou atualize os lembretes abertos que usam um documento antes de arquivá-lo. Downloads exigem permissão de acesso à origem.

## Banco e verificação

A versão 13 de Climatização acrescenta locais, ambientes, modelos e fichas técnicas de equipamentos. Em `/climatizacao/locais`, use um cliente ativo da filial e informe endereço, responsável e dados de acesso. A ficha do local permite iniciar o cadastro do ambiente já vinculado. Desde a versão 71, `/climatizacao/locais/novo` e `/climatizacao/locais/{id}/editar` usam a mesma página Razor para endereço detalhado, telefone, situação, observação e agrupamento das preventivas. O formulário de clientes de Climatização usa tipo de pessoa e telefone da filial nos dois modos. Em `/climatizacao/configuracoes/empresa?aba=atendimento`, a administração ajusta as exigências de foto e assinatura para novas ordens. A etapa de execução usa o mesmo conjunto de requisitos no formulário online e no modo de campo. A configuração de atendimento também oferece prazos de chegada e resolução por prioridade. A ficha da ordem permite registrar chegada e consultar metas, horários e situação. A carteira e o quadro de ordens usam os mesmos marcos. Em `/climatizacao/ambientes`, informe uso, área, ocupação e dados do PMOC. Em `/climatizacao/modelos-equipamentos`, cadastre modelo, fabricante, tipo, capacidade, refrigerante e dados técnicos.

A ficha em `/climatizacao/equipamentos` vincula o ambiente e o modelo. Informe código, série ou patrimônio, observações e data de instalação. A capacidade e o refrigerante podem usar os valores do modelo. Em **Cadastros anteriores**, o equipamento existente pode receber os vínculos conservando seu código e identificador. As fichas permitem editar, arquivar e restaurar conforme os vínculos ativos.

Abra **Cadastro assistido e importação** no menu **Ativos e locais** ou pelo cliente, local ou ambiente existente. Escolha **Texto**, **Planilha**, **Foto**, **Áudio** ou **PDF** e, se desejar, informe a origem. Para planilha CSV ou XLSX, use as colunas do modelo, até 100 registros por arquivo de 2 MB. Formate documento, código e série como texto no XLSX. No texto, escreva rótulos como `Cliente`, `Local`, `Endereço`, `Ambiente`, `Fabricante`, `Modelo`, `Código` e `Série` e separe registros por uma linha em branco. Foto, PDF e áudio exigem os leitores locais configurados.

Em **Gerar prévia**, confira o resultado de cada linha. Use **Conferir ou corrigir todos os campos** e **Revisar dados** para corrigir a leitura, preencher informações faltantes ou tratar divergências. Um cliente novo exige endereço para o vínculo da filial. Quando a mesma importação cria vários locais desse cliente, o endereço da primeira linha do cliente é usado no vínculo inicial. Clientes, locais, ambientes e modelos compatíveis são reaproveitados. O código do equipamento já existente preserva seu identificador e os campos conferidos. Divergências exigem revisão pela ficha individual. **Confirmar importação** grava a revisão conferida e abre o protocolo no **Histórico de importações**. Os atalhos do histórico abrem os cadastros nas telas de edição regulares.

A versão 14 acrescenta `contrato_clima`, `contrato_clima_equipamento`, `rotina_clima` e `rotina_clima_execucao`. Em `/climatizacao/contratos`, o administrador da filial gerencia a vigência, a cobertura por equipamento, o escopo e a periodicidade. O valor mensal exige permissão financeira. O equipamento e o cliente coberto pertencem à mesma filial. O contrato com rotinas ativas exige arquivá-las primeiro.

Na ficha de um contrato ativo, escolha **Renovar contrato**, informe o novo fim e o motivo e confira a prévia. O novo período começa no dia seguinte ao fim atual. A prévia mostra quantas rotinas voltam a ter uma próxima execução dentro da vigência. Administradores com Financeiro podem ajustar o valor mensal, informar zero para o novo período ou deixar em branco para manter o último valor.

Após confirmar, a ficha exibe o histórico de renovações e libera o termo preservado em PDF para quem tem acesso financeiro. As rotinas retomam a geração conforme a configuração existente e mantêm seus ciclos anteriores. Cada mensalidade usa o valor aplicado ao vencimento e conserva o vínculo com a renovação que a originou. O formulário de edição protege as datas e os valores históricos.

Em **Assinatura do termo**, o administrador com Operações e Financeiro informa o nome e o e-mail do signatário e escolhe uma validade de até 30 dias. A tela mostra o link na emissão e mantém o histórico, a revogação de convites vigentes e o download do comprovante assinado. O destinatário abre o link, solicita um código para o e-mail cadastrado e confirma o código antes de consultar o termo em PDF. Após a leitura, registra expressamente o aceite e pode baixar o comprovante com o signatário, o e-mail verificado, a data e a hora de Brasília e o resumo SHA-256 do termo.

Em `/climatizacao/procedimentos`, o administrador usa a mesma página para cadastrar e editar nome, serviço vinculado, tipo de manutenção, fonte, instruções, seções e passos. Cada passo é uma linha e recebe uma resposta durante a execução. É possível exigir foto, consultar versões anteriores, arquivar e restaurar. O arquivamento exige retirar o modelo das rotinas ativas. O técnico com acesso a Operações pode consultar os procedimentos da filial.

Selecione um procedimento ativo ao abrir uma ordem ou um procedimento preventivo ao criar uma rotina. A rotina gera cada ordem com a revisão vigente naquele momento. A ordem conserva essa revisão, as instruções, as respostas e a regra de foto. O PMOC inclui os passos planejados e o relatório de manutenção inclui as respostas registradas. Para ordens que exigem foto, use **Trabalho de campo** com o profissional atribuído. A API autenticada fica em `/climatizacao/api/v1/procedimentos`.

Em **Comercial**, abra **Oportunidades e clientes sem atendimento**. Cadastre uma necessidade a partir da ficha do cliente, da carteira ou de uma ordem autorizada. Informe origem, urgência, contato e previsão de retorno conforme o caso. Ao consultar clientes sem atendimento, a data inicial recorta as execuções de manutenção registradas na filial. O resumo acompanha os filtros das oportunidades. O técnico gerencia as próprias oportunidades, e a estimativa requer permissão financeira.

Em **Orçamentos de climatização**, cadastre ou edite o rascunho com itens, quantidades, preços, validade, forma de pagamento e condições. O total usa os itens, desconto e acréscimo. Ao criar pelo botão da oportunidade, o sistema reaproveita o cliente e a necessidade. Baixe o PDF e registre quando a proposta for apresentada, aceita ou recusada. As notas internas ficam na carteira. O histórico registra a decisão, a pessoa responsável pelo registro e o horário.

Após o aceite, gere uma ordem ou um contrato conforme o destino da proposta. A opção de gerar ordem no aceite exige equipamento e data de execução. A ordem mostra os itens técnicos e a origem comercial. A cobrança usa o total aprovado. No contrato, o total da proposta entra como valor mensal e a vigência é informada na conversão. As APIs ficam em `/climatizacao/api/v1/oportunidades` e `/climatizacao/api/v1/orcamentos`.

Em **Comercial**, abra **Portal e documentos do cliente**. Selecione cliente, local e um PDF de PMOC, relatório de manutenção, garantia emitida ou orçamento apresentado. A ficha do cliente filtra os links. O histórico de emissão e a ficha do orçamento oferecem o atalho **Preparar link para o cliente**. Para um orçamento sem equipamento, escolha o local ativo do mesmo cliente. A gestão exige administrador com permissão de Operações. Compartilhar um orçamento exige também Financeiro.

Confira **Prévia de acesso**, defina a validade e gere o link. O endereço aparece na emissão e pode ser copiado da tela. Qualquer pessoa com esse endereço acessa a cópia do PDF selecionado até o fim da data indicada, no horário de Brasília. Em **Editar link**, altere a validade enquanto o acesso estiver ativo. A ficha permite gerar uma nova chave ou revogar o acesso. A troca da chave invalida o endereço anterior. O servidor revalida a situação também quando o cliente baixa o arquivo. A API de gestão fica em `/climatizacao/api/v1/portal-cliente`.

Em `/climatizacao/rotinas`, a ficha da rotina abre a ordem do ciclo com o equipamento e o responsável vinculados. A geração manual aceita reenvio sem criar outra ordem. A recorrência mensal, trimestral, semestral ou anual preserva o dia de referência. O histórico mostra a data planejada, a situação e o acesso à ordem. O técnico consulta a rotina atribuída a ele e, no histórico, as ordens que pode acessar. A ordem preserva o nome do contrato e o procedimento da data de geração. A etapa de PMOC e a prévia do PDF reaproveitam esse procedimento. Cadastro e edição usam a mesma página Razor em cada recurso.

A versão 15 acrescenta `visita_clima`. A agenda em `/climatizacao/agenda` oferece calendário semanal e lista com filtros por período, cliente, local, equipamento, profissional e situação. **Agendar visita técnica** e **Editar visita técnica** usam a mesma página. A visita informa o horário local e a duração, vincula o responsável à ordem e fornece a data e a janela para a etapa Agenda. O cancelamento preserva o histórico e libera o horário para outra visita. A alteração e o cancelamento ficam disponíveis antes da execução. O técnico consulta as visitas atribuídas a ele.

Em `/climatizacao/relatorio-pmoc`, a carteira usa o prazo atualizado da ordem e a conformidade usa a data original do ciclo. A conformidade mostra resultados e temperatura quando registrados na etapa de execução e projeta os próximos ciclos de rotinas ativas dentro da vigência. Uma previsão ainda sem ordem aparece na tela e nos arquivos. Os filtros por local, equipamento, situação e período valem para totais, CSV e prévia em PDF. O relatório usa a filial selecionada e limita o técnico às ordens e rotinas atribuídas.

A versão 16 acrescenta a autorização e o apontador da tarefa automática em `rotina_clima`. O histórico `rotina_clima_execucao` registra a origem da geração. Em **Gerar ordem automaticamente**, o administrador agenda o próximo ciclo na fila persistente. Na data prevista, o worker gera a mesma ordem que a ação manual geraria. A ordem, o ciclo e o agendamento seguinte são gravados juntos. Antecipar manualmente o ciclo, desabilitar a opção ou arquivar a rotina substitui a tarefa pendente. Se a vigência ficar curta, a fila aguarda extensão do contrato ou ajuste da rotina.

O worker usa a autorização do administrador que habilitou a opção e revalida empresa, filial, operação, técnico, equipamento e vigência. A ficha exibe a próxima tentativa ou o motivo da revisão. Um administrador com acesso pode editar a rotina e salvar com a opção marcada para autorizar de novo. Falhas transitórias são revertidas e reenfileiradas. A geração de ordem usa a conta de serviço de Climatização e registra a autoria da autorização na auditoria.

Na publicação de Climatização, aplique a migração 16 e as concessões do worker definidas em `src/Tonni.Worker/LocalBootstrap.cs` antes de iniciar a aplicação e o worker atualizados. O provisionamento local do MySQL já aplica essas concessões.

O teste `node tests/crud-http.mjs` confirma geração, reenvio, fim e extensão da vigência. Para testar também falha parcial, retentativa, revogação e concorrência com geração manual, configure `TONNI_QA_CLIMATE_SCHEMA` com o próprio esquema descartável `tonni_qa_` servido pelo host, `TONNI_QA_CLIMATE_MYSQL` com o caminho do cliente MySQL e `MYSQL_PWD` com a senha administrativa de teste. O host aceita `TONNI_QA_WORKER_DATABASES` para verificar os privilégios com conta de serviço restrita ao mesmo esquema.

A versão 17 acrescenta `lancamento_clima` e `baixa_clima`. O contrato pode ter valor mensal, dia de vencimento e **Gerar mensalidade automaticamente desde o início da vigência**. O dia é ajustado ao fim de meses mais curtos. A geração registra uma mensalidade por competência, com o valor vigente no momento da criação. Uma alteração posterior no contrato vale para as próximas competências. A fila revalida a permissão financeira de quem ativou a opção e o contrato e o cliente de origem. A ficha do contrato também permite gerar a próxima mensalidade manualmente e consultar os lançamentos relacionados.

Em `/climatizacao/recebimentos`, a filial consulta mensalidades, cobranças de ordens, recebimentos e despesas manuais. A cobrança positiva é registrada junto com a etapa da ordem. Ordens encerradas antes da atualização podem vincular a cobrança pelo histórico. Cadastro e edição de lançamentos manuais usam a mesma página. Baixas parciais ou totais registram forma, data e autor. O estorno preserva a baixa original e recupera o saldo. A tela oferece busca, filtros, CSV, prévia de cobrança e comprovante. Consulta e exportação exigem permissão financeira, e os lançamentos e as baixas exigem perfil Administrador.

Abra **Receitas e despesas recorrentes** a partir da carteira para cadastrar um valor periódico. Informe tipo, valor, descrição, frequência, dia de vencimento e início da vigência. Categoria, cliente e encerramento são opcionais. O cadastro e a edição usam a mesma página. O primeiro vencimento é a primeira ocorrência do dia escolhido dentro da vigência. Em meses mais curtos, o sistema usa o último dia. A opção **Quinzena** acrescenta 15 dias corridos a cada vencimento, a partir da primeira ocorrência.

A ficha mostra o próximo lançamento. Gere manualmente ou marque **Gerar automaticamente no vencimento**. O worker gera vencimentos pendentes em ordem. Depois da primeira emissão, o tipo, a frequência, o dia de vencimento e o início ficam fixos para preservar a sequência. Alterações de valor, descrição, categoria e cliente valem para novos lançamentos. O arquivamento interrompe futuras gerações e conserva o histórico. Em **Ver lançamentos gerados**, a filial pode exportar, baixar ou estornar os registros de origem. As receitas geradas entram no faturamento da filial pelo vencimento.

Em `/climatizacao/visitas` e `/climatizacao/historico`, a lista usa os eventos de execução confirmados das ordens. A ficha informa serviço, temperatura, responsável e conclusão técnica, com acesso às evidências e ao PDF da etapa de manutenção. A ficha do equipamento abre o histórico filtrado. A agenda e a ordem conservam o vínculo com a visita realizada. O técnico consulta apenas as execuções das ordens atribuídas.

A versão 18 acrescenta `garantia_clima`, com vínculo à execução da ordem por empresa e filial. Em `/climatizacao/garantias`, o administrador inicia o termo pela visita realizada. Cadastro e edição usam a mesma página. Informe tipo de serviço, data inicial, prazo em dias e condições. A edição termina na emissão, que preserva o PDF, a data e o responsável. A situação acompanha a vigência e o arquivamento conserva o documento original. A aplicação grava auditoria de cadastro, edição, geração de prévia, emissão, acesso ao PDF, arquivamento e restauração.

Em **Garantias de serviço → Regras de emissão**, o administrador define o prazo e as condições para cada tipo de visita da filial. A opção de emissão automática começa desmarcada. Quando ela está ativa e a ordem fecha com execução confirmada, o sistema emite um termo se a ordem ainda não tiver garantia registrada. A vigência começa na data da visita realizada ou, na ausência dela, na confirmação da execução. Alterar a regra afeta apenas as próximas emissões.

O detalhe da ordem e as etapas exibem **Retorno durante a garantia** quando o mesmo equipamento do cliente tem um termo anterior vigente. A data consultada vem da visita realizada, do agendamento ou da abertura da ordem, nessa ordem. O atalho para o termo aparece somente para quem já tem acesso à ordem anterior.

Na ficha de uma garantia emitida com local ativo, use **Compartilhar termo com cliente**. O portal abre com o cliente, o local e o termo selecionados. Confira a prévia, defina até quando o endereço pode ser aberto e copie o link gerado. Essa data controla o acesso ao PDF. As datas da garantia ficam preservadas no termo emitido. Arquivar a garantia ou a ordem revoga os links do termo. Após restaurar a origem, gere um novo link para compartilhar de novo.

A versão 19 acrescenta `registro_visita_clima` e `evidencia_visita_clima`. Em **Manutenções realizadas**, **Registrar visita realizada** abre o formulário de data, equipamento do cliente, serviço, tipo, temperatura, produto de limpeza, peças e observações. O administrador escolhe um técnico da filial ou informa o prestador externo. O técnico registra a própria execução. A mesma página permite correções até a confirmação ou solicitação de aprovação da agenda ou execução. Cada visita registra um equipamento e abre uma ordem vinculada pelo fluxo vigente da empresa.

Em `/climatizacao/visitas`, combine cliente, local, equipamento, origem, período e busca por ordem, rotina ou responsável. A situação pode ser **Em revisão**, **Aguardando aprovação**, **Não realizadas**, **Aprovadas**, **Recusadas** ou **Confirmadas sem aprovação**. A lista também separa **Consertos**. Os totais acompanham os filtros da consulta. **Não realizadas** reúne agendamentos cancelados ou encerrados sem execução registrada. A ficha informa qual é o caso.

**Registrar conserto feito** está em **Manutenções realizadas** e na ficha de equipamento ativo. Selecione cliente, local e equipamento. Informe a data, a causa e o que foi feito. Horário, fotos e assinatura são opcionais. O mesmo formulário permite editar o registro enquanto a revisão ainda não começou.

Em **Peças do conserto**, informe a descrição, a quantidade e a unidade de cada consumível. Com um código de estoque, o cadastro fornece o nome e a unidade, e a confirmação da execução baixa a quantidade. Consulte a causa e as peças na ficha do conserto e no PDF de manutenção.

**Lançar folha preenchida** abre o mesmo formulário de visita com anexo obrigatório em PDF, PNG, JPEG ou WebP. Assinatura, fotos e folha compartilham o limite de oito arquivos e 3 MB por envio. O arquivo fica na ficha da visita com acesso por filial e atribuição da ordem. A aprovação usa a etapa de execução da ordem, e o relatório do PMOC registra o aprovador da execução confirmada. [Operação](operacao.md#manutenções-realizadas-em-climatização)

Na seção **Assinatura da visita**, desenhe com o mouse ou toque e clique em **Confirmar assinatura** antes de salvar. Use **Limpar assinatura** para refazer. Um novo traço exige nova confirmação. Também é possível anexar uma imagem. A assinatura é opcional e conta no limite de oito imagens e 3 MB por envio. A ficha permite acrescentar uma assinatura a uma visita sem assinatura antes da revisão. Uma assinatura já registrada continua disponível na ficha e acompanha a ordem.

A visita aparece imediatamente na lista, com **Revisão pendente** até que a etapa de execução seja confirmada. A ordem reaproveita data, horário e informações técnicas registradas. A garantia fica disponível após a confirmação da execução. O PMOC usa a data real. A prévia e o PDF de manutenção apresentam responsável, data, produto de limpeza, peças e a assinatura registrada. A ficha visualiza a assinatura e permite baixar as evidências mediante autorização da ordem.

Na ficha do cliente, use **Dar baixa no estoque** para selecionar a peça e o local em uma página inteira. Informe a quantidade e, se necessário, a observação. Com Financeiro, informe o custo unitário desta saída ou deixe o campo em branco para usar o custo cadastrado. O histórico preserva o local, o custo e o saldo após a baixa. [Operação](operacao.md#estoque-no-cliente-de-climatização)

Na ficha do cliente, abra **Cadastrar peça no estoque** para escolher um produto existente ou cadastrar um novo. O formulário sugere locais do cliente e permite informar outro. Informe a quantidade, o custo opcional e a observação da entrada. Outra entrada do mesmo produto no mesmo local atualiza o saldo da posição. A ficha mostra a movimentação e preserva os dados da entrada. [Operação](operacao.md#estoque-no-cliente-de-climatização)

A versão 20 acrescenta `peca_clima` e `movimento_peca_clima`. Em `/climatizacao/estoque`, o cadastro e a edição usam a mesma página, com código curto gerado pelo sistema, local de armazenamento, unidade, fornecedor e modelo opcional. O estoque pode pertencer a um cliente da filial. Entradas, saídas avulsas e ajustes ficam no histórico. O arquivamento exige saldo zero e a peça pode ser restaurada.

Na etapa **Execução da manutenção**, informe uma peça e sua quantidade por linha, como **PC001: 2**. A prévia mostra saldo e compatibilidade. A conclusão confirma a baixa na mesma transação da ordem, inclusive em sincronizações do modo de campo e etapas aprovadas. A ficha registra o movimento e permite devolver parte ou todo o consumo, preservando o custo unitário da baixa. Só quem tem permissão financeira vê custos. A descrição livre de peças da visita retrospectiva fica disponível no relatório. A baixa utiliza os códigos informados na etapa de execução.

A versão 21 acrescenta `custo_clima` e `tarifa_custo_clima`. Em **Custos, deslocamento e comissões**, o administrador com permissão financeira cadastra e edita lançamentos na mesma página. A filial configura os valores padrão por hora e por quilômetro em **Tarifas da filial**. O lançamento preserva a tarifa e o total confirmados. Comissão exige beneficiário e lançamento de centro de custo exige o nome do centro. O vínculo à ordem pode ser selecionado na ficha ou preenchido pelo atalho na própria ordem.

O relatório filtra por período, categoria, ordem, centro, busca e situação. O mesmo recorte vale para a tela, CSV e PDF. Peças usam a data, a quantidade e o custo do movimento de estoque. Devoluções entram como crédito na data em que foram registradas. O relatório identifica movimentos sem preço e soma os valores informados. Os lançamentos de custo registram a apuração operacional. Os pagamentos e recebimentos ficam na área financeira.

Em **Lançamentos de Climatização → Cadastrar lançamento**, informe o valor total e o primeiro vencimento. Selecione de 1 a 24 parcelas mensais. Informe uma observação para a ficha e, se o valor já foi recebido ou pago, escolha a data, a forma e a conta de caixa da baixa. A ficha permite abrir as outras parcelas da série. O formulário de edição reaproveita os campos cadastrais da parcela. [Operação](operacao.md#parcelas-e-baixa-no-cadastro-em-climatização)

Em **Custos, deslocamento e comissões → Comissões de serviço**, consulte data, técnico, cliente, OS, regra, base, valor e situação. A ficha do cliente abre **Comissões do cliente** com o filtro já aplicado. Filtre por datas, cliente, técnico e situação e escolha 10, 25, 30, 50 ou 100 itens por página. **Ver detalhes** abre a comissão, com acesso à cobrança de origem e ao repasse, e preserva o recorte na volta. [Operação](operacao.md#carteira-de-comissões-de-climatização)

Em **Comissões de serviço → Regras de comissão**, o administrador com acesso ao Financeiro cadastra uma regra por técnico e filial. Cadastro e edição usam a mesma página, com **Salvar** e **Cancelar**. A edição mostra o técnico vinculado e permite ativar ou inativar a regra. Escolha um percentual de até 100% ou um valor fixo em reais por ordem. O cálculo ocorre quando a ordem é concluída com execução confirmada e conserva o tipo, a taxa e a base aplicados. Para o percentual, a base é o valor da ordem. Quando existe orçamento vinculado, a base usa apenas os itens de serviço e distribui o desconto ou acréscimo na proporção dos itens.

Em **Gerar retroativas**, indique o período e confirme a prévia das ordens concluídas elegíveis. A geração usa as regras ativas e preserva as comissões já registradas. A carteira filtra por período, cliente e técnico.

Abra a comissão para conferir sua origem. A quitação integral da cobrança libera o lançamento do repasse como uma despesa vinculada. Para uma comissão fixa de ordem sem cobrança, o repasse fica disponível após a conclusão. Registre baixas e estornos pela ficha financeira. Se um estorno reabrir a cobrança de origem, novas baixas do repasse ficam suspensas até a quitação. O relatório de custos conta a comissão uma única vez.

| Cadastro | Criação | Edição | Página Razor |
|---|---|---|---|
| Custo de Climatização | `/climatizacao/custos/novo` | `/climatizacao/custos/{id}/editar` | `ClimateCostForm` |
| Regra de comissão | `/climatizacao/custos/comissoes/regras/nova` | `/climatizacao/custos/comissoes/regras/{id}/editar` | `ClimateCommissionRuleForm` |

No navegador interno, o perfil Administrador da filial de teste abriu a lista de custos, consultou o lançamento vinculado a uma ordem e abriu a edição. A ficha exibiu 2,5 horas, tarifa histórica de R$ 90,00 e total de R$ 225,00. A lista exibiu as baixas e os créditos de devolução com o valor do movimento de origem.

Nos relatórios gerais de Climatização, cobranças de ordens entram na data de conclusão da ordem. Mensalidades e outros recebimentos manuais entram no período de vencimento. O total usa lançamentos ativos e inclui valores antigos de ordens cuja cobrança ainda não foi vinculada. Despesas ficam na consulta financeira da filial.

### Nota fiscal de serviço

Abra **Nota fiscal de serviço** no Comercial, na ordem concluída com cobrança ou na ficha da mensalidade. A gestão exige perfil Administrador com permissões de Operações e Financeiro na filial. Em **Configurar filial emissora**, informe razão social, CNPJ, código IBGE do município, endereço e CEP. A inscrição municipal é opcional.

Em **Configuração da NFS-e**, informe, conforme o cadastro fiscal da filial, o código nacional padrão, o NBS associado, a opção do Simples Nacional, a apuração de ME ou EPP e o regime especial. O código nacional preenche documentos novos e pode ser alterado para a operação. O NBS padrão acompanha o código ao qual foi vinculado. A prévia e o PDF conservam os parâmetros aplicáveis à revisão.

Para continuar uma numeração usada em outro emissor de homologação, informe a série e o último número da DPS. O Tonni mostra o próximo número sugerido a partir do maior valor externo informado ou do maior número registrado na fila daquela série na filial. Ao voltar a uma série já configurada, deixe o último número externo em branco para recuperar o histórico. Use a numeração do seu emissor na assinatura. [Esquemas da Produção Restrita](https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/producao-restrita)

Escolha a cobrança, o ambiente, o código nacional de tributação do serviço e a discriminação. Revise a prévia com o total da cobrança. **Novo documento** e **Editar documento** usam o mesmo formulário. A ficha vincula a origem, o PDF sem valor fiscal e as revisões associadas às tentativas. A opção **Simular retorno local** confere os dados salvos e preserva o resultado no histórico.

Com a filial habilitada para Produção Restrita, a ficha recebe o XML assinado da DPS. A validação confere o leiaute e os dados do emitente, do tomador, do serviço e da cobrança. Acompanhe o status e use a consulta pelo identificador da DPS quando o resultado estiver em verificação. A ficha oferece o download do XML da NFS-e após retorno válido. A emissão oficial depende da homologação descrita no [guia de operação](operacao.md).

### Sensores, temperatura e alarmes

Em **Sensores e conexões**, filtre por origem ou abra a lista pelo ambiente ou equipamento. As duas origens oferecem cadastro com o vínculo preenchido. Use **Cadastrar sensor** ou **Editar sensor** para abrir o mesmo formulário. Informe o ambiente ou equipamento, conexão, referência de hardware para fonte externa, unidade, faixa, precisão e intervalo esperado. A referência de temperatura e a calibração são opcionais. **Prévia de conexão** confere os vínculos e mostra a situação da configuração. Para mudar o local, a fonte ou a unidade de um sensor com histórico ou regras, cadastre outro sensor. O sensor inativo preserva as medições.

Em **Monitoramento de temperatura**, veja a leitura mais recente, o horário, a faixa e a situação. Abra o sensor para filtrar o histórico por período. Em fonte de teste ou manual, o administrador com Operações informa temperatura, data e hora de Brasília. As leituras guardam o valor bruto e o corrigido. Leituras antigas fora da sequência ficam no histórico e não reabrem alarmes. Origens externas usam a [entrada autenticada de telemetria](operacao.md#sensores-de-temperatura-em-climatização).

Na ficha do sensor, **Cadastrar regra** e **Editar regra** usam o mesmo formulário. Confirme faixa, persistência mínima e responsável pela ordem quando a abertura automática estiver habilitada. A contagem usa leituras consecutivas do mesmo lado da faixa. Um intervalo superior a três vezes o intervalo esperado reinicia a contagem enquanto não houver alarme aberto. O retorno à faixa encerra o alarme e mantém o histórico e a ordem. A lista de alarmes oferece filtro por sensor, período e situação. Na ficha, o administrador pode reconhecer, registrar observação, abrir ordem manual quando necessário ou repetir o envio de teste. O reenvio mantém a leitura, o alarme e a ordem. As ordens de fonte de teste são identificadas pelo assunto. A ordem e o alarme dão acesso um ao outro conforme a autorização do usuário.

### Calculadoras de climatização

Em **Capacidade informada**, digite a carga térmica e confira os indicadores em BTU/h por metro quadrado e por pessoa, além dos modelos ativos da filial com capacidade nominal suficiente. O atalho **Comparar capacidade térmica** da ficha de ambiente reaproveita a área e a ocupação quando alternar entre **Capacidade informada** e **BTU de ar-condicionado**.

Em **BTU de ar-condicionado**, informe área ou comprimento e largura, incidência de sol, ocupação, pé-direito e potência das fontes internas. A prévia mostra as parcelas da estimativa, a capacidade nominal de referência que cobre toda a carga e os modelos ativos da filial. A ficha de cada modelo abre em outra aba e preserva o cálculo. Para pé-direito acima de 3 m, use **Capacidade informada** com uma carga calculada pelo responsável técnico.

Em **Carga térmica de câmara fria**, informe as dimensões da câmara, o isolamento e as temperaturas de cada lado. Use as seções expansíveis para incluir produto, massa recebida e estocada, temperaturas de chegada e final, prazo de resfriamento, iluminação, ventiladores e pessoas. Nas opções de operação é possível rever a espessura e a condutividade, a temperatura do piso, a umidade, as trocas de ar, as horas do compressor e a margem. O resultado detalha as cargas de transmissão, infiltração, resfriamento ou congelamento, respiração, ventiladores, iluminação e pessoas. A estimativa inclui BTU/h, kW, kcal/h e TR e mostra as premissas usadas.

Em **Consumo**, informe potência, horas de uso por dia, dias e, se desejar, outra potência e a tarifa para estimar o custo. Em **Deslocamento**, informe a distância, ida e volta, despesas e uma distância alternativa se houver. Quem tem permissão financeira pode usar a tarifa por quilômetro configurada na filial. Os cálculos são consultas e ficam na página.

Em **Pressão × temperatura**, escolha um dos 12 fluidos, o sentido da conversão e a referência da pressão. A conversão mostra as linhas de líquido saturado (bolha) e vapor saturado (orvalho), a média e cinco pontos próximos da tabela. Ao converter de pressão para temperatura, o deslizamento térmico corresponde à diferença entre orvalho e bolha na pressão informada. A altitude ajusta a referência manométrica e, em branco, assume o nível do mar.

Em **Superaquecimento e sub-resfriamento**, preencha a pressão e a temperatura de uma ou das duas linhas. A sucção usa o orvalho e a linha de líquido usa a bolha. Em **Unidades padrão**, salve a pressão em bar, PSI ou kgf/cm² e a temperatura em Celsius ou Fahrenheit. A preferência acompanha a conta em Climatização. Cada cálculo pode usar outras unidades.

### Ordens, PMOC e equipamentos

**Nova ordem deste equipamento** preenche o cliente e vincula os dados técnicos da abertura. As etapas de local e equipamento usam essa referência. A ficha lista as ordens recentes que o usuário pode consultar. A prévia do PMOC e o PDF emitido usam a identificação, o endereço, o ambiente, a ocupação e os dados técnicos preservados. Alterações posteriores no cadastro passam a valer em novas ordens.

**Prévia da etiqueta QR** abre `/climatizacao/equipamentos/etiquetas` com o equipamento da ficha. Pela lista ou pelo menu, filtre por nome, código ou vínculo e selecione até 25 equipamentos ativos para imprimir. A etiqueta mostra o código do equipamento e um QR com o endereço permanente da ficha. Quem abre o endereço passa pela autenticação e pelas permissões de Operações na empresa e filial corretas.

Na mesma tela, **Escanear etiqueta** aceita fotografar o QR ou escolher uma imagem. O navegador reduz e converte a imagem em tons de cinza, e o endpoint `/climatizacao/api/v1/equipamentos/escanear` lê os pixels em memória. A foto fica fora do armazenamento. Também é possível digitar o código impresso para abrir a ficha. A geração e as consultas por imagem ou código registram auditoria. A etiqueta é derivada do equipamento existente. O recurso dispensa migração de banco.

No navegador interno, o Administrador da filial selecionou dois equipamentos, conferiu os dois QR da prévia e abriu a ficha pelo código impresso. Em tela estreita, o teste automatizado gerou o PDF de impressão, leu uma imagem com o QR publicado na prévia e abriu a ficha original. A leitura da mesma imagem retornou 404 sob o contexto de outra filial. O teste HTTP também cobre seleção fora do limite, equipamento arquivado, consulta sem sessão e entrada de imagem inválida.

### Nota do cliente em Climatização

Abra **Nota do cliente** em `/climatizacao/nota-do-cliente`. O administrador com Operações pode habilitar o envio na filial. A lista fica disponível também para quem tem Relatórios. Mostra ordem, cliente, previsão do envio, situação em cada canal, data e hora da resposta, nota e comentário. Use **Mostrar apenas respondidas** para consultar somente as respostas. A contagem e a nota média se referem à filial atual.

O cliente usa `/climatizacao/avaliar-atendimento` pelo link recebido. A nota de 1 a 5 é obrigatória. O comentário é opcional e aceita até mil caracteres. O link expira 14 dias após a data prevista e registra uma resposta por ordem. A mesma resposta aparece no histórico mesmo quando o convite foi enviado pelos dois canais.

A fila consulta o e-mail e os contatos ativos da filial. Em **Contatos da filial**, escolha **WhatsApp** como canal preferido e informe o número com DDD para incluir esse contato quando o envio adicional estiver ligado. [Operação](operacao.md#nota-do-cliente-em-climatização)

### Solicitação de atendimento por QR em Climatização

Na ficha do equipamento, o administrador com Operações e Clientes abre **QR de atendimento**. A etiqueta é ativada por equipamento e pode ser impressa, suspensa ou substituída. A substituição invalida o QR anterior. A etiqueta técnica de consulta da ficha continua disponível no mesmo menu de equipamentos.

O formulário público pede nome, descrição do problema e pelo menos um meio de retorno entre telefone com DDD e e-mail. Depois do envio, mostra um protocolo curto. O QR fica indisponível se o vínculo com o cliente mudar ou se o equipamento, ambiente, local, modelo, cliente na filial ou filial estiverem inativos.

Em **Solicitações de atendimento por QR**, a filial filtra por situação, protocolo ou código do equipamento. No detalhe, o administrador registra o motivo da recusa ou informa o prazo para criar uma ordem de serviço. A ordem aponta para o equipamento e o cliente originais e mostra a descrição recebida. O contato fica na solicitação. O histórico preserva a decisão e os pedidos continuam na triagem quando a etiqueta é suspensa.

A versão 4 do esquema acrescenta colunas de situação e versão e cria a tabela de cadastros operacionais por segmento. O Worker aplica a migração com `--migrate`. Na instalação local, `node infra/start-local.mjs --migrate` aplica as migrações e atualiza as concessões antes de iniciar as aplicações.

### Extintores e identificação

Em **Extintores e identificação**, **Novo extintor** e **Editar** abrem o mesmo formulário. Informe cliente da filial, local de instalação, número de série ou chassi, agente e capacidade. A ficha aceita fabricante, classe de fogo, número do lacre, próxima revisão inicial, referência da etiqueta e observações técnicas. O número de série é preservado na edição. Para completar uma ficha existente, abra **Editar** e registre o vínculo com o cliente e os dados técnicos.

Busque por série, cliente, local, referência QR ou número do lacre. O lacre informado é um dado da ficha. A ordem registra o selo aplicado e o resultado da inspeção no histórico. A ficha mostra a situação corrente e o histórico autorizado com recebimento, lote, inspeção, serviço, selo e entrega. **Prévia da etiqueta QR** abre uma versão para impressão cujo código leva à ficha com autenticação. Para transferir o equipamento entre clientes da filial, encerre antes a guarda da oficina e os agendamentos e planos de recarga ativos.

A versão 12 de Extintores registra coletas e entradas de balcão em `/extintores/operacao/recebimentos`. Localize a ordem, indique origem, local, data e responsável, e informe os números de série ativos da filial, um por linha. Extintores com cliente vinculado precisam corresponder ao cliente da ordem. A ficha preserva a identificação recebida e dá acesso ao cadastro de cada equipamento. Em `/extintores/operacao/lotes`, confirme a data e o responsável da oficina. A ordem usa um único lote, com código e quantidade derivados do recebimento. A entrega libera os itens para um novo recebimento. O endereço `/extintores/api/v1/ordens/{id}/oficina` apresenta o mesmo recebimento e lote para o contexto autorizado.

A versão 13 de Extintores guarda a inspeção de cada item do lote. Em `/extintores/operacao/inspecoes`, registre lacre, condição visual, manômetro, resultado e, quando aplicável, pressão, próxima revisão, observação e foto. O técnico pode usar o mesmo checklist no modo de campo da ordem atribuída. A etapa exige resposta para todos os extintores do lote e preserva o resultado por série. A API da oficina mostra as inspeções registradas e o certificado recupera os resultados da inspeção vinculada à ordem. O histórico já registrado continua disponível.

O painel `/extintores/validade` mostra ao administrador a revisão inicial cadastrada até a primeira inspeção do cliente atual. Com a inspeção registrada, prevalece o resultado mais recente. O técnico consulta inspeções das ordens atribuídas. A data de referência classifica os prazos e o intervalo define quais revisões futuras entram no recorte. As contagens de até 7 e até 30 dias incluem a própria data de referência. Uma ficha ou inspeção sem data entra no filtro **Sem prazo informado**. O painel permite abrir a ficha ou a inspeção, consultar indicações de recarga em ordens abertas e conferir a prévia do aviso. CSV e PDF usam os mesmos filtros e registram a exportação na auditoria. A API `/extintores/api/v1/validade` aceita os filtros `filial`, `q`, `data`, `dias` e `situacao`, com paginação por `page` e `size`.

A versão 14 de Extintores acrescenta a agenda em `/extintores/agenda`. O administrador agenda coleta, recarga ou entrega, ajusta a data, o horário e o técnico e consulta a ordem vinculada. O técnico consulta os compromissos atribuídos a ele. A opção **Agendar recarga** no painel de validades mantém o vínculo com o cliente, o número de série e a inspeção mais recente. Se a etapa de recarga estiver pendente em uma ordem aberta, a agenda usa essa ordem. Nos demais casos, a ficha do compromisso permite criar uma nova ordem e o recebimento já oferece o número de série previsto. O registro da etapa vinculada conclui o compromisso. Os endpoints em `/extintores/api/v1/agenda` seguem as mesmas permissões e validações.

A versão 26 de Extintores acrescenta `rota_coleta` e `rota_coleta_parada`. Em **Rotas de coleta e entrega**, filtre por data, código, situação ou responsável. No formulário compartilhado de cadastro e edição, escolha o responsável e informe a sequência de ordens. Uma rota pode combinar coletas de ordens na etapa de recebimento e entregas de ordens na expedição com extintores sob guarda da oficina. A ficha mostra o endereço e a janela de cada parada, a quilometragem prevista informada e as confirmações.

Antes do despacho, atribua todas as ordens ao responsável selecionado. O técnico consulta as rotas despachadas em seu nome. Cada parada abre a etapa vinculada e é confirmada pelo seu registro efetivo, inclusive quando a etapa exige aprovação. O administrador conclui a rota após a última confirmação. O cancelamento justificado libera as paradas pendentes para outra rota e preserva as confirmadas. A API em `/extintores/api/v1/rota-coleta` aplica as mesmas permissões.

Em **Rotas de coleta e entrega → Planejar rotas**, deixe a data vazia para consultar as ordens abertas elegíveis ou informe o vencimento. Indique o endereço da base e até 10 veículos. Selecione as ordens ou planeje o recorte inteiro quando houver capacidade. A prévia organiza até 24 paradas por veículo e mostra sequência, distância e tempo de deslocamento, com retorno à base.

Na simulação, as coordenadas e as distâncias são fictícias. Com **Google Maps**, o Tonni resolve os endereços e distribui as paradas entre os veículos. Use o modo **Heurístico** para manter a sequência calculada pelo Tonni ou **Ordem sugerida pelo Google Maps** para que o provedor reordene as paradas de cada veículo. [Geocodificação](https://developers.google.com/maps/documentation/geocoding/geocoding) · [Otimização das paradas](https://developers.google.com/maps/documentation/routes/opt-way)

**Usar sequência** abre o formulário normal de **Nova rota** com as paradas na ordem da prévia. O link valida novamente a etapa, a disponibilidade e o endereço das ordens. Informe o responsável, reveja as janelas e salve. A quilometragem simulada fica em branco no cadastro. A API usa `/extintores/api/v1/rota-coleta/planejamento`, com `/previa` e `/usar` para gerar e aproveitar os roteiros.

A versão 15 de Extintores acrescenta o plano e o histórico de recargas programadas em `/extintores/recargas-programadas`. O administrador pode partir da última inspeção no painel de validades ou buscar pelo número de série e usar o mesmo formulário para cadastro e edição. Cada plano ativo pertence a um extintor da filial. **Programar próxima recarga** cria um compromisso e avança a data na mesma transação. Um plano mensal com dia de referência 31 passa pelo último dia de fevereiro e volta ao dia 31 em março. O histórico preserva a situação e o valor previsto de cada compromisso. Com permissão financeira, o valor aparece como sugestão no orçamento da ordem criada pelo compromisso. Comunicação e emissão fiscal seguem pendentes.

A versão 16 de Extintores acrescenta `material_oficina`, `servico_extintor` e `material_oficina_movimento`. Em `/extintores/estoque`, o administrador cadastra e edita o lote na mesma página, registra a quantidade inicial, entradas e ajustes e pode arquivar um lote com saldo zero. Código, categoria, lote e unidade identificam o material no histórico. O técnico consulta os lotes da filial e as baixas das ordens às quais está atribuído. A API `/extintores/api/v1/estoque` aplica as mesmas permissões.

Em **Manutenção e recarga**, o formulário da ordem apresenta um grupo por extintor recebido. Informe os materiais no formato **código: quantidade**, um por linha. **Prévia da baixa** soma o consumo do mesmo lote na ordem e mostra quantidade e saldo. Ao concluir a etapa, o sistema revalida os lotes da filial e grava a baixa junto com o serviço por série. A sincronização offline usa a mesma operação. Se algum saldo for insuficiente, nenhuma baixa é gravada. O histórico do material informa a ordem, a série, o responsável e o saldo após cada baixa. Ordens antigas preservam seus registros de etapa já concluídos.

A versão 17 de Extintores acrescenta `selo_extintor`. Em **Selo e rastreabilidade**, informe a situação e a data por número de série. **Aplicado** usa um identificador novo e um lote de selos ativo na filial. A ordem e a baixa de uma unidade por extintor são gravadas na mesma transação. **Mantido** reaproveita o último selo cadastrado para aquele extintor quando o serviço foi registrado sem intervenção. A conferência preserva o saldo, inclusive quando o lote original já foi arquivado. Em `/extintores/selos`, filtre por selo, lote, série, ordem ou situação. O técnico vê as ordens atribuídas a ele na filial. O PDF inclui os selos do evento usado na emissão. Registros antigos continuam disponíveis no histórico da ordem.

### Certificados e comprovantes do cliente em Extintores

O administrador com permissão de Operações abre o histórico de emissões da ordem e seleciona **Link e QR para o cliente**. A carteira `/extintores/certificados-cliente` também permite escolher uma emissão da filial. O mesmo formulário cria e edita a validade e as observações internas. A ordem, o cliente e a emissão vêm do documento registrado. A carteira pesquisa por cliente, documento, ordem ou código curto e filtra a situação. A ficha mostra o total de consultas ao documento e oferece link e QR para impressão.

Em `/extintores/consultar-certificado`, o cliente abre o QR ou o link e baixa o PDF registrado. Um código substituído, revogado ou vencido perde o acesso. Arquivar o cliente ou a ordem suspende o acesso. Uma nova validade para um vínculo expirado ou revogado gera outro código. A renovação de um link ativo permite trocar apenas o código, com invalidação imediata do anterior.

Na ficha do acesso, o administrador com permissões de Operações e Clientes escolhe o e-mail principal ou um contato ativo do mesmo cliente e da mesma filial. **Enviar link por e-mail** registra a solicitação na fila. O histórico exibe endereço mascarado, horário e situação. Pedidos que usam um código substituído ou dados de contato alterados aparecem como **Desatualizado**. A seção de envio orienta o cadastro quando o cliente está sem e-mail.

Com WhatsApp habilitado na filial, **Enviar link por WhatsApp** usa os contatos ativos do cliente com telefone brasileiro e DDD. Escolha o telefone cadastrado e confirme. O histórico identifica o canal e mostra o telefone mascarado. A fila confere novamente o contato antes de enviar e registra o aceite do provedor.

A versão 18 de Extintores acrescenta `inventario_oficina` e `inventario_oficina_item`. Em **Movimentos e inventário**, o administrador pode iniciar uma conferência de até 40 lotes ativos. Informe **código: quantidade** por linha e o motivo. A prévia mostra saldo no sistema, quantidade contada e diferença. A confirmação revalida a versão de cada lote e aplica as diferenças na mesma transação. Qualquer conflito pede nova prévia, preservando os saldos. Lotes sem diferença ficam registrados na contagem. O reenvio dos mesmos dados recupera o protocolo original.

Em `/extintores/inventario`, consulte entradas, saídas e ajustes por material, lote ou referência. Em `/extintores/inventario/contagens`, o histórico mostra protocolo, responsável, motivo, saldos conferidos e ajustes. Cada ajuste do inventário aponta para a contagem que o gerou. O técnico consulta a contagem e os movimentos da sua filial, com as baixas de ordem limitadas às atribuições. Entradas e saídas manuais estão disponíveis ao administrador na ficha do material.

Informe a marca no cadastro ou na edição do material para usá-la como filtro no estoque e na contagem. A marca é opcional. Em **Nova contagem**, selecione categoria e marca, use **Filtrar lotes** e adicione os lotes que vai conferir. A quantidade continua sendo informada por lote e pode ser zero. O formulário conserva as quantidades e o motivo quando os filtros são consultados.

A prévia compara as quantidades físicas com o saldo atual. Ao confirmar, o Tonni confere se os lotes ainda pertencem ao recorte, verifica suas versões e registra a marca dos itens no histórico. Uma alteração posterior no cadastro do lote preserva a marca registrada na contagem anterior.

A versão 19 de Extintores acrescenta fornecedor, compra, itens e recebimento. Em `/extintores/fornecedores`, cadastro e edição usam o mesmo formulário. Documento, contatos, endereço e observações pertencem à filial. O arquivamento exige encerrar compras pendentes.

Em `/extintores/compras`, a compra reúne fornecedor ativo, datas, até 40 lotes e quantidades. Total, frete e forma de pagamento exigem permissão financeira para consulta e edição. A compra pode ser editada antes da primeira entrada. **Receber materiais** mostra a prévia e permite entregar parte ou todo o saldo. O servidor revalida o pedido, a versão e os lotes e grava a entrada no estoque na mesma transação. O histórico identifica o protocolo **RC**, a data, a referência e o responsável. A partir dele é possível abrir os movimentos daquela entrada e voltar da movimentação à compra. O cancelamento encerra somente o saldo pendente e conserva os recebimentos anteriores.

A versão 20 de Extintores acrescenta conta a pagar, parcelas e lançamentos de pagamento. Em `/extintores/contas-a-pagar`, cadastre uma conta manual ou use **Gerar conta a pagar** em uma compra totalmente recebida. Cada compra pode originar uma conta. As parcelas somam o valor total informado na compra. O frete permanece no campo próprio da compra. Cadastro e edição usam o mesmo formulário, com até 24 parcelas. A edição fica disponível antes do primeiro pagamento.

**Registrar pagamento** registra um pagamento já efetuado e permite baixar parte da parcela. O estorno mantém o histórico e referencia o registro original. Um pagamento não pode exceder o saldo e o reenvio idêntico devolve o lançamento existente. Uma conta pode ser cancelada e restaurada quando seu saldo pago é zero. Consulta, CSV, histórico e valores exigem permissão financeira na filial. Alterações exigem também o perfil Administrador. O relatório e o CSV mostram a data e a forma do último pagamento não estornado. Consultas, exportações e alterações ficam na auditoria.

A versão 21 de Extintores acrescenta conta a receber e lançamentos de recebimento. Em **Cobrança**, informe valor, vencimento e forma de pagamento prevista. A etapa confirmada gera uma cobrança `CR` por ordem com valor positivo. Para ordens encerradas antes da migração, **Gerar conta a receber desta ordem** usa o evento de cobrança existente. Em `/extintores/contas-a-receber`, cadastro e edição manual usam o mesmo formulário. O vínculo da ordem preserva os dados de origem. O cancelamento e a restauração ficam disponíveis para cobranças manuais com saldo recebido zero.

A versão 23 acrescenta `conta_receber_parcela` e vincula cada baixa à parcela de origem. Na migração, cada cobrança existente recebe a parcela 1 com o mesmo vencimento, total e valor recebido. As baixas, estornos e códigos dos recibos existentes são preservados.

O administrador com permissão financeira pode informar parcelas na cobrança manual ou abrir **Parcelar cobrança** na ficha manual ou da ordem. A prévia organiza os vencimentos e confere se a soma corresponde ao valor de origem. A confirmação usa a versão da cobrança. O histórico de baixas e estornos passa a proteger o parcelamento contra reedição após o primeiro recebimento. A ficha mostra o saldo total e o vencimento em aberto mais antigo. A baixa é aplicada somente à parcela escolhida e o estorno reabre o saldo daquela parcela. A listagem e o CSV usam a situação e o vencimento de cada parcela no mesmo recorte. A API mantém a consulta por cobrança e oferece a consulta por parcelas em `/extintores/api/v1/contas-a-receber/parcelas`.

Em **Contas a receber → Configurar Pix**, o administrador com permissão financeira cadastra ou atualiza a chave da própria filial. Na ficha da cobrança, escolha **Cobrar Pix** ou abra a ação da parcela. A emissão recupera o saldo em aberto e gera QR Code estático e Pix Copia e Cola. Após conferir o crédito no banco, **Registrar recebimento** abre a baixa com a parcela, o valor e a referência do Pix preenchidos. O recibo e o caixa refletem a baixa confirmada. O histórico mantém os códigos anteriores quando muda o saldo ou a configuração.

No navegador interno, uma cobrança fictícia de R$ 100,01 foi dividida em R$ 40,00 e R$ 60,01. A prévia, a ficha salva e o formulário de baixa apresentaram os vencimentos e valores da parcela escolhida. O teste automatizado quitou somente a segunda parcela e abriu o recibo `2/2`. A migração em MySQL de teste preservou 16 cobranças e 22 baixas ou estornos. Os totais, os vencimentos e o recebido coincidiram em todas as cobranças migradas.

### Régua de cobrança em Extintores e Água e Gás

Em **Contas a receber → Régua de cobrança → Configurar régua de cobrança**, o administrador com acesso a Financeiro e Clientes escolhe um canal habilitado na filial, o horário de Brasília e até cinco dias em relação ao vencimento. Use números negativos para avisar antes, zero para a data do vencimento e números positivos para avisar depois. A configuração inicial vem desativada, com E-mail, horário de 09h e os dias −3, 0 e 3. **Conferir prévia** calcula os totais de parcelas elegíveis, sem contato válido e já programadas. O cadastro inicial e a edição usam a mesma página.

O atalho na lista abre o histórico de toda a filial. O atalho na ficha abre o mesmo histórico filtrado pela cobrança. A consulta exige Financeiro e mostra protocolo, parcela, vencimento, saldo programado, canal, situação, hora de envio e tentativas. A baixa, o cancelamento, a alteração da parcela ou do contato e a pausa da configuração podem impedir um envio já programado. Nesse caso, o histórico mostra o motivo. A régua atua sobre parcelas em aberto e a baixa continua no fluxo financeiro.

### Curva ABC e DRE de Extintores

Em **Relatórios → Curva ABC de produtos**, informe o período de vendas e, se necessário, busque pelo nome ou código e escolha uma classe. A consulta agrupa pelos códigos de estoque nas vendas confirmadas de balcão. O faturamento por produto é o valor bruto menos desconto proporcional e estornos. O estorno é considerado na data do cancelamento. A participação usa o faturamento líquido positivo da filial. As classes atingem os limites de 80% e 95% preservando empates. Produtos com líquido zero ou negativo ficam em **Sem classe**. Filtros de busca e classe preservam a classificação da filial.

Em **Relatórios → DRE gerencial**, escolha **Mensal** e o ano para consultar as 12 competências, ou **Período** e as datas para abrir a composição consolidada. Vendas entram quando confirmadas. Cobranças e contas a pagar ativas entram pela emissão, e lançamentos avulsos entram pela data do registro financeiro. O recebimento de uma parcela afeta o caixa. As contas de compras de estoque aparecem em separado. A composição separa custo dos materiais vendidos, custo consumido na oficina e custo recuperado no estorno. Enquanto houver saídas ou estornos com custo em aberto, a margem após materiais aparece como **A apurar**.

Os dois relatórios exigem perfil Administrador, Relatórios e Financeiro na filial. CSV e PDF usam o mesmo recorte da consulta.

### Custos de estoque em Extintores

Em **Controle de estoque**, um administrador com Operações e Financeiro pode informar o custo unitário do saldo inicial ou confirmar o custo do saldo atual no mesmo formulário do lote. O campo em branco conserva o custo atual ao editar. A ficha e o histórico exibem valores para quem tem acesso financeiro, e a valoração do saldo fica registrada com data e responsável.

Em **Compras → Receber materiais**, acrescente o custo de aquisição unitário como terceiro valor na linha do lote, por exemplo `LOTE-A: 12: 6,1250`. **Conferir recebimento** mostra o custo informado, o valor da entrada e o valor do novo saldo quando apurável. A confirmação atualiza a média ponderada do lote. Uma compra recebida sem custo deixa a valoração do saldo em aberto. Com saldo anterior sem custo, a entrada com custo preserva seu valor no histórico e o saldo total continua a apurar.

Vendas, manutenção e aplicação de selos usam o valor proporcional do saldo no instante da baixa. O estorno de balcão repõe a quantidade e o mesmo valor que saiu, inclusive quando o custo médio mudou depois da venda. As consultas e as exportações do DRE mostram os valores históricos. A atualização do custo do saldo vale para os próximos movimentos.

### Configurações comerciais de Extintores

Em **Operação → Configurações comerciais**, o administrador com Operações e Financeiro configura o prazo inicial do orçamento e a mensagem do recibo na filial atual. O prazo inicial é de 15 dias e pode ser ajustado de 1 a 365. O formulário do orçamento permite alterar a data sugerida. Ao editar, o mesmo formulário carrega a data gravada no rascunho.

A frente de caixa captura o rodapé ao confirmar a venda. O botão **Baixar recibo** usa a mensagem dessa confirmação em todas as emissões. Deixe a mensagem em branco para emitir sem rodapé. A configuração passa a valer nas próximas confirmações.

Em **Pagamentos e comunicação**, preencha o banco, a agência e a conta que aparecem na ficha da cobrança enquanto houver saldo. O e-mail informado acompanha os novos orçamentos e seus PDFs. Cada revisão conserva o endereço usado na sua criação.

Com o WhatsApp cadastrado, o histórico da régua mostra **Avisar responsável pelo WhatsApp** ao encontrar uma falha no recorte exibido. A opção prepara uma mensagem genérica para o responsável da filial. O envio é confirmado no aplicativo de mensagens.

### Caixa e fechamento de Extintores

A versão 24 de Extintores acrescenta `caixa_lancamento` e `caixa_fechamento`. Em **Fluxo de caixa**, as baixas e os estornos entram na data do movimento. O valor em aberto de uma conta entra somente quando a baixa é registrada. O lançamento avulso usa o mesmo formulário em `/extintores/caixa/novo` e `/extintores/caixa/{id}/editar`, com tipo, data, valor, descrição e referência. O saldo inicial soma o histórico da filial anterior ao recorte. Busca e tipo filtram movimentos e subtotais. Os saldos exibem a posição total da filial em cada data.

Em **Fechamento mensal**, escolha um mês já encerrado no calendário, confira a prévia e confirme. A confirmação verifica se os movimentos mudaram após a prévia, grava protocolo e revisão e preserva o extrato usado no PDF e no CSV. As competências seguintes devem ser fechadas em sequência. Os lançamentos avulsos, os pagamentos e os recebimentos retroativos seguem o bloqueio de datas até o último mês fechado. Um estorno registrado em mês aberto entra na data do estorno. A última revisão ativa pode ser reaberta com justificativa e confirmada de novo. Os relatórios das revisões anteriores permanecem disponíveis à filial.

No navegador interno, a prévia de uma saída fictícia de R$ 15,50 exibiu o movimento de −R$ 15,50 antes de salvar. O histórico da filial de teste exibiu a revisão reaberta, a justificativa, os totais e os links de exportação. Em tela estreita, o teste automatizado conferiu a prévia e a gravação de um avulso, comparou o formulário de edição, confirmou o mês, conferiu o lançamento no CSV e reabriu a competência. Os testes HTTP validaram também a rejeição de uma prévia desatualizada, o bloqueio das baixas retroativas e a igualdade do PDF da revisão anterior após novo fechamento.

Em **Frente de caixa**, registre até 25 itens por venda. Use o código de um lote ativo de peça ou consumível, ou descreva um serviço. Informe quantidade, preço, pagamento e desconto. A prévia mostra os dados do recibo e o saldo dos produtos. Salvar cria um rascunho com protocolo VB. A edição no mesmo formulário mantém esse protocolo. A confirmação revalida o saldo, baixa apenas os produtos e lança o total líquido no caixa do dia. O recibo comercial em PDF usa os dados da venda gravada.

O cancelamento de uma venda confirmada exige motivo, devolve os produtos aos lotes e registra o estorno no fluxo de caixa na data do cancelamento. A operação confere a competência e mantém o histórico da venda e dos movimentos. O cancelamento de um rascunho apenas encerra o registro. A API em `/extintores/api/v1/balcao` usa as mesmas regras. A emissão fiscal segue na carteira de documentos fiscais prevista no plano.

Em **Documentos fiscais**, use os atalhos da venda confirmada ou da cobrança vinculada à ordem. Uma venda mista permite preparar NF-e para os produtos e NFS-e para os serviços. A prévia atribui o desconto proporcionalmente aos subtotais e destina o restante dos centavos aos serviços. A soma dos dois documentos coincide com o valor recebido. A cobrança da ordem permite preparar NFS-e com os dados da cobrança e o vínculo à ordem.

Para salvar, gere a prévia e confira os dados da filial e o ambiente. A tentativa de simulação usa o rascunho de Homologação e registra data, responsável, resultado e PDF da versão usada. Se a venda for estornada, a nova tentativa registra a rejeição e mantém disponível o PDF da tentativa anterior. O PDF usa a marca **Sem valor fiscal**. A carteira e a API exigem perfil Administrador com operações e finanças na filial.

Para enviar uma NFS-e em produção restrita, configure a filial emissora, preencha o código nacional e a discriminação no formulário e salve a prévia. A ficha recebe o XML da DPS assinada e registra o processamento na SEFIN Nacional. Para vendas com desconto, a DPS deve trazer o valor bruto dos serviços e o desconto da prévia em campos próprios. Quando houver resultado autorizado, a ficha disponibiliza o XML para download.

Para uma NF-e de produto, abra a ficha de **Homologação** com destinatário identificado. No painel **SEFAZ de Minas Gerais**, anexe o XML assinado. O Tonni confere os produtos e a parte do desconto atribuída a eles. Acompanhe o retorno, consulte pela chave quando necessário e baixe o XML com protocolo quando autorizado. [Configuração de homologação](operacao.md#nf-e-de-produtos-em-extintores-e-água-e-gás)

Em **Consulta assistida**, digite uma pergunta ou escolha um exemplo, como **Quais extintores vencem em dezembro?** ou **Quais cobranças da oficina estão em aberto?**. A tela reconhece expressões de período por regras locais. Um mês escrito sem ano usa o ano atual. As datas preenchidas no formulário têm prioridade. Use o campo **Cliente, série ou código** para restringir a busca. Cada resposta mostra os registros, a data usada no filtro e os atalhos autorizados para as fichas e telas de origem.

Validades usam a revisão da ficha ou da última inspeção conforme o painel da filial. Perguntas sobre extintores inspecionados retornam equipamentos com inspeção registrada. Em cobranças, a origem separa ordens de oficina e títulos avulsos. O período usa o vencimento da parcela ou a emissão da cobrança, conforme a pergunta. Os totais abrangem todas as parcelas filtradas e o saldo respeita baixas, estornos e cancelamentos. Em orçamentos, a consulta usa a data do registro ou o prazo da ordem ainda na etapa de orçamento. A página e a API `/extintores/api/v1/consulta` usam as permissões de cada fonte na filial atual.

Em **Orçamentos e aprovações**, abra **Novo orçamento** pela carteira ou pela ordem com inspeção concluída. Cadastro e edição usam o mesmo formulário. Confira cliente, lote e validade, escolha o serviço para cada série e informe descrição e valor. Para recarga programada de um extintor, o formulário sugere o valor previsto. Cada revisão tem um protocolo `OR` e fica acessível no histórico da ordem.

O administrador com permissões de Operação e Financeiro registra a apresentação, consulta a prévia em PDF e informa a decisão do cliente, quem respondeu e por qual meio. Em caso de reprovação, registre o motivo e use **Nova revisão** para reaproveitar os itens. Depois do aceite, use **Registrar etapa na ordem**. A regra interna da empresa pode pedir outra aprovação antes de liberar a oficina. O tipo de serviço por série e o valor da cobrança seguem a revisão aplicada. A tela registra o meio da resposta recebida. A comunicação com o cliente ocorre fora da carteira.

**Registrar recebimento** permite baixar parte ou todo o saldo. Os lançamentos preservam data, forma, responsável e referência. O estorno referencia o recebimento original e devolve o valor ao saldo. A prévia indica quando houve estorno e o PDF conserva o conteúdo do recibo `RR` original. A lista e o CSV usam os mesmos filtros e mostram o último recebimento válido. Consulta, download, exportação e alterações ficam na auditoria. O acesso exige permissão financeira na filial. Alterações na ficha exigem também perfil Administrador.

Em Segurança Eletrônica, a versão 5 acrescenta unidades monitoradas, instalações, ocorrências e histórico da ocorrência. As rotas `/seguranca/unidades`, `/seguranca/instalacoes`, `/seguranca/ocorrencias`, `/seguranca/triagem` e `/seguranca/integracao-central` usam esses registros. O protocolo é deduplicado por empresa, filial, referência e ambiente. A triagem cria uma ordem para o responsável e reaproveita os dados da unidade, sistema e ocorrência nas etapas iniciais. Uma ocorrência com ordem vinculada pode ser resolvida após a conclusão da ordem.

A versão 6 de Segurança Eletrônica acrescenta peças e seu histórico de estoque. Em `/seguranca/pecas`, o cadastro e a edição usam o mesmo formulário. O saldo inicial, as entradas e os ajustes são registrados pelo administrador. A ficha da ordem dá acesso à baixa e à devolução vinculadas. O histórico registra quantidade, saldo após o movimento, motivo e autor. O arquivamento exige saldo zero.

Em `/seguranca/historico`, a linha do tempo usa as ações registradas nas ocorrências e permite filtrar por unidade, sistema e período. Em `/seguranca/desempenho`, os filtros de filial, unidade, técnico, categoria e período também valem para o CSV. O prazo é comparado com a data de resolução. A primeira visita é medida pelo primeiro checklist registrado.

Em **Ordem de atendimento** (`/seguranca/ordens`), os administradores podem abrir **Primeiros passos** para acessar o cadastro da empresa, equipe, cliente, checklist e primeira ordem. Os indicadores **Pendente**, **Em execução** e **Concluída** abrem os respectivos recortes. O técnico consulta suas ordens atribuídas.

Busque pelo nome do cliente, assunto ou código da ordem. Combine situação e tipo com **Hoje** ou **Esta semana**, aplicados à data agendada. Selecione a ordenação por data da solicitação, data agendada ou número da ordem. A tabela apresenta os equipamentos e serviços vinculados e abre a ficha pelo código. **Nova ordem** e **Editar operação** usam o mesmo formulário. Ao voltar à lista, a busca, os filtros e a página são conservados.

Em **Nova ordem** ou ao editar uma ordem que permite trocar o cliente, abra **Pesquisar cliente**. Busque por nome, razão social ou nome fantasia. Com a permissão de Clientes, também é possível buscar por CPF ou CNPJ e conferir o documento no resultado. A coluna **Cidade** reúne cidade e UF dos endereços ativos da filial. Use **Selecionar** para preencher o cliente. Ao trocar a ficha, a ordem mantém assunto, situação, prazo e observações e oferece as unidades, os sistemas e os equipamentos do novo cliente.

Em **Nova ordem**, escolha o tipo e a situação inicial. **Pendente** deixa o atendimento aguardando o início. **Em execução** exige um responsável habilitado e registra a data e a hora ao salvar. Para uma ordem pendente já atribuída, use **Iniciar execução** na ficha. O início deixa a primeira etapa disponível para preenchimento. **Início registrado** é a data mostrada na ficha, na carteira e no relatório. O primeiro checklist tem sua própria coluna no relatório.

Em **Agenda de instalações e manutenções** (`/seguranca/agenda`), escolha **Dia**, **Semana**, **Mês** ou **Lista**. **Hoje**, **Período anterior** e **Próximo período** mantêm os filtros da consulta. A data no calendário abre a visão do dia. A semana começa na segunda-feira, no horário de São Paulo. Uma visita que atravessa a meia-noite aparece nos dias que ocupa.

O administrador pode filtrar por unidade, responsável, situação ou **Sem técnico**. Em uma visita avulsa, escolha **Sem técnico** para reservar o horário enquanto a atribuição está em aberto. **Atribuir técnico ou editar visita** abre o mesmo formulário do cadastro. Após salvar a atribuição, **Criar ordem da visita** fica disponível. A agenda verifica sobreposição para o técnico atribuído. Visitas de plano exigem responsável, e o técnico consulta apenas as próprias visitas.

Em `/seguranca/preventivas`, cada plano tem unidade, sistema, técnico, modelo, horário e periodicidade mensal, trimestral ou anual. Ao programar uma visita, a próxima data é recalculada. A recorrência preserva o dia de referência quando volta a um mês que o comporta. Em `/seguranca/checklists`, novas revisões podem mudar perguntas e evidências obrigatórias. Visitas existentes preservam a revisão aplicada. O técnico preenche as respostas, envia foto e assinatura no modo de campo e emite o PDF pela ordem concluída.

Em **Checklists por sistema**, **Cadastrar modelo** e **Editar e publicar revisão** usam o mesmo formulário. O administrador pode descrever o modelo, acrescentar ou remover perguntas, escolher **Sim, Não ou Não se aplica**, **Número**, **Texto** ou **Seleção**, e marcar a resposta obrigatória de cada pergunta. Em **Seleção**, informe de 2 a 12 opções distintas, uma por linha. A ficha consulta as revisões anteriores e mostra os tipos e a obrigatoriedade de cada item.

A visita captura a revisão quando é programada. A ordem e o modo de campo exibem as perguntas e as orientações dessa revisão. Ao concluir, o sistema valida os valores e as escolhas no servidor. O relatório técnico inclui as respostas confirmadas. As perguntas opcionais deixadas em branco ficam sem resposta no histórico.

O diretório acrescenta `cliente_contato` e `cliente_endereco` às tabelas de cada segmento. A migração eleva os segmentos à versão 5 e Segurança Eletrônica à versão 8. A criação de uma base de demonstração inclui registros fictícios para os clientes de cada filial.

A configuração de apresentação acrescenta `aparencia_empresa` em cada produto. O esquema chega à versão 6 e Segurança Eletrônica à versão 9. A tabela guarda um registro por empresa e o PNG privado de até 256 KB. O formulário permite substituir ou remover a imagem na mesma transação e a URL do logotipo exige sessão no contexto da empresa. Cada publicação de aparência registra uma ação de auditoria e rejeita versões desatualizadas do formulário.

A migração de modelos cria `modelo_documento` e `modelo_revisao` em cada produto e acrescenta ao fluxo a referência composta à revisão da própria empresa. O esquema chega à versão 7 e Segurança Eletrônica à versão 10. O PDF final de fluxos anteriores é emitido com a configuração que já estava registrada na ordem.

A migração de aprovação cria `ordem_aprovacao` por produto, com vínculo à empresa, filial e ordem. O esquema chega à versão 8 e Segurança Eletrônica à versão 11. As decisões registram solicitante, aprovador, datas, regras aplicadas e justificativa. O reenvio da mesma operação recupera o andamento já registrado.

A migração de transições acrescenta `held` a `ordem_evento` e preserva os eventos anteriores como registros normais. O esquema chega à versão 9 e Segurança Eletrônica à versão 12. O histórico informa a retenção e mostra as etapas dispensadas como **Não se aplica**.

Em `/{segmento}/configuracao/etapas`, **Nova etapa** abre o mesmo formulário usado para editar. A etapa adicional pode ser posicionada após uma etapa do segmento e usar campos personalizados e regras de aprovação. A classificação Operacional, Financeira ou Clínica é definida no cadastro. A classificação Clínica está disponível em SST. Etapas operacionais podem aparecer na fila offline do técnico responsável e exigir foto e assinatura. Etapas clínicas e financeiras ficam disponíveis online conforme as permissões.

Publicações e arquivamentos geram uma versão do fluxo. Ordens abertas mantêm suas posições, formulários, evidências e permissões da versão aplicada. Os destinos alternativos preservam as etapas adicionais do percurso. A configuração usa o registro de versões existente no MySQL.

### Localização nas fotos em Segurança Eletrônica

O administrador da empresa pode habilitar **Localização nas fotos** no menu ou pela busca. A opção vale para as ordens abertas com a revisão publicada. Na etapa de atendimento, selecione a **Foto do atendimento** e acione **Obter localização do dispositivo**. Se o aparelho informar a localização, o sistema vincula ao registro as coordenadas, o horário e a precisão disponível. **Remover localização** mantém a foto escolhida. A troca de foto exige obter a localização novamente.

No modo de campo, salve a foto e a descrição na tela **Fotos e evidências de campo**. Complete o checklist e registre o andamento para enviar a etapa à fila. Depois da sincronização, ou do registro direto pela etapa conectada, a foto carimbada e a localização ficam no histórico da ordem.

### Frota em Segurança Eletrônica

Em **Frota**, o administrador da empresa pode ativar o recurso. O plano vigente libera **Cadastrar veículo**, **Registrar uso** e os lançamentos de abastecimento, manutenção e revisão. A busca aceita identificação, placa ou modelo. O mesmo formulário atende cadastro e edição, e o arquivamento preserva o histórico.

Na ficha da ordem, **Registrar deslocamento** preenche a ordem e o condutor responsável. Informe o veículo, a data e a quilometragem inicial. Depois, registre a quilometragem final em **Encerrar uso**. O histórico da ordem mostra os deslocamentos e a distância. O técnico vê seus usos na filial. A ficha do veículo mostra as leituras, a situação das revisões e os totais do período. Valores ficam disponíveis a administradores com acesso ao Financeiro.

### PMOC nos planos de Segurança Eletrônica

O administrador da empresa com Operações ativa **PMOC nos planos de manutenção** pelo menu ou pela busca de telas. Em **Planos de manutenção**, abra a ficha e escolha **PMOC**. **Cadastrar dados técnicos** e **Editar dados técnicos** abrem o mesmo formulário em página inteira. Informe responsável, registro profissional e ART. Em cada equipamento, informe ambiente, identificação, descrição e capacidade em BTU/h. O formulário aceita até 40 equipamentos e exige identificações distintas.

Use **Conferir prévia** para revisar cliente, unidade, programação, equipamentos e capacidade total. **Confirmar emissão** grava um PDF no histórico com protocolo, autor, data e hora. A prévia, a emissão e o download exigem Relatórios. Se a unidade ou o sistema do plano mudar, revise e salve os dados técnicos antes de emitir novamente. Os PDFs anteriores continuam na ficha mesmo após arquivamento do plano ou desativação da opção.

### Meu plano em Segurança Eletrônica

Na matriz, o administrador com acesso ao Financeiro abre **Meu plano** pelo menu ou pela busca. A página mostra o período de teste, o plano em vigor, a próxima vigência e o histórico. Use **Mensal** ou **Anual**, informe os técnicos adicionais e acione **Conferir valor**. **Alterar opções** volta ao formulário com os dados preenchidos. **Solicitar contratação** gera um protocolo **PL001** e registra as condições exibidas. A situação fica **Aguardando análise** até a decisão. Durante a análise, a página oferece **Cancelar solicitação**. Um plano aprovado começa na data indicada. Quando o plano é ativado durante o teste, a vigência apresenta a conversão.

## Estrutura ocupacional de Medicina e SST

### Contatos da filial em SST

Em `/sst/contatos`, consulte os contatos do cliente pela busca de nome, tipo, marcador e situação. Use **Somente favoritos** para reduzir o recorte. **Cadastrar contato** e **Editar** abrem o mesmo formulário em página inteira. A lista e a ficha mostram o tipo, a data de entrada e os marcadores. O atalho **Abrir WhatsApp** aparece para contatos ativos que usam esse canal e têm número válido com DDD ou código internacional. O atalho abre uma conversa para o usuário escrever a mensagem.

Selecione os contatos ativos, individualmente ou pela caixa no cabeçalho, e use **Arquivar selecionados**. A seleção se limita à página atual. O sistema verifica as versões, o cliente e a filial de todos os contatos antes de arquivar. Para reativar, filtre por **Arquivados** e use **Restaurar** na ficha. Os filtros acompanham o cadastro, a edição e o retorno à lista. A API usa `GET /sst/api/v1/contatos` com `tipo`, `marcador` e `favoritos`. Envie uma lista de até 25 itens com `id` e `version` a `POST /sst/api/v1/contatos/arquivar-selecao`. As operações exigem permissão **Clientes** na filial.

### Empregadores, estabelecimentos e grupos de exposição

A versão 13 do esquema acrescenta estabelecimentos, funções, vínculos de trabalhadores, grupos de exposição, vínculos de grupo e a referência ocupacional da ordem. O empregador usa a ficha de cliente da empresa. Na filial, a ficha do cliente abre o cadastro de estabelecimento. A ficha do estabelecimento dá acesso a funções, trabalhadores e grupos. Cada cadastro usa a mesma página em **Cadastrar** e **Editar**.

Em **Empregadores** (`/sst/clientes`), combine a busca geral com os filtros de nome, e-mail, inscrição e situação. A inscrição aceita partes do CPF ou do CNPJ, com ou sem máscara. Clique no título de uma coluna para ordenar e escolha 5, 10, 25, 50 ou 100 linhas por página. **Cadastrar empregador** e **Editar** usam a mesma página Razor. Salvar ou cancelar preserva a busca, a ordenação e a página. A ficha mostra o grupo do empregador quando informado e abre o cadastro de estabelecimento da mesma filial.

Em **Estabelecimentos** (`/sst/empregadores`), filtre por nome, inscrição, empregador, responsável e situação. A opção **Linhas por página** usa os mesmos tamanhos da carteira de empregadores. A coluna **Última inspeção** mostra a inspeção concluída e ativa mais recente que a pessoa pode consultar e abre sua ficha. A carteira e a ficha também mostram os e-mails para relatórios daquele estabelecimento. No formulário de cadastro e edição, separe os endereços por vírgula, ponto e vírgula ou quebra de linha. O sistema valida e remove repetições ao salvar.

Em **Setores e funções** (`/sst/setores`), combine estabelecimento, CBO, nome da função e situação. O filtro de CBO aceita o código com ou sem máscara. A lista mostra o total do recorte, permite ordenar e oferece 5, 10, 25, 50 ou 100 linhas por página. Clique em **Trabalhadores ativos** para abrir a lista da função no estabelecimento. Se cadastrar um trabalhador a partir desse recorte, o formulário já traz a função e o estabelecimento. O arquivamento da função verifica os vínculos ativos antes de gravar.

O trabalhador recebe matrícula, estabelecimento, função, data de admissão e tipo de vínculo. A função identifica também o setor. Em **Cadastros anteriores**, a ação **Vincular estabelecimento e função** reaproveita a matrícula e o identificador existentes. O arquivamento de um cadastro respeita os vínculos ativos na filial.

Em **Trabalhadores** (`/sst/trabalhadores`), combine nome, matrícula, estabelecimento, função, GHE, vínculo e situação. Os cabeçalhos ordenam a lista e o total acompanha o recorte. Escolha 10, 25, 50, 100, 200, 500 ou 700 linhas por página. Os GHEs ativos na tabela abrem suas fichas. A edição, o cadastro e o retorno da ficha preservam os filtros e a página.

Use **Buscar por CPF** para procurar um CPF completo já configurado na ficha. O formulário envia o CPF ao servidor e a navegação usa um filtro protegido válido por 20 minutos para o mesmo usuário, empresa e filial. Use **Limpar busca por CPF** para conservar os outros filtros. Quem tem permissão de Relatórios pode abrir a **Ficha de EPI** individual ou selecionar até 80 trabalhadores na página e usar **Gerar fichas de EPI**. A ação abre a prévia com as entregas confirmadas no último mês. Na prévia, ajuste o período e baixe o PDF. **Importar trabalhadores** abre a importação por planilha do estabelecimento.

O GHE registra o ambiente principal, os ambientes complementares, as funções incluídas e os trabalhadores vinculados. As funções devem pertencer ao estabelecimento do grupo. A ficha do trabalhador e a ficha do GHE abrem a ordem para o par selecionado. Trabalhador, matrícula, função, empregador, estabelecimento e GHE ficam preservados na ordem. A alteração dos cadastros passa a valer em novas ordens. A autorização clínica continua sendo aplicada em atendimento e ASO.

As rotas são `/sst/empregadores`, `/sst/setores`, `/sst/trabalhadores` e `/sst/ghe`. A API usa `/sst/api/v1/estrutura/{recurso}`. Listas, fichas e alterações passam pelo escopo operacional da filial e registram auditoria.

`tests/crud-http.mjs` verifica a atualização do cadastro anterior, o bloqueio de vínculos fora da filial e a preservação dos dados de ordens existentes. `tests/browser.mjs` percorre empregador, estabelecimento, função, trabalhador e GHE em tela estreita, abre a ordem pelo grupo e confere os dados preenchidos na primeira etapa.

### Importação de GHE

Na lista de GHE, abra **Importar GHE** e baixe o modelo XLSX. Na aba **GHE e Funções**, informe o grupo, o setor e uma função por linha. As funções devem estar ativas e corresponder a um único cadastro em cada estabelecimento selecionado. Na aba **GHE e Ambientes**, informe um ambiente por linha. O primeiro será o principal e os demais aparecem na ficha e na emissão do PGR.

Na aba **Riscos e Medidas de Controle**, informe o perigo e a categoria para cadastrar o risco no inventário. Probabilidade e gravidade aceitam valores de 1 a 3 e podem permanecer vazias em conjunto para avaliação posterior. Repita os dados do risco para acrescentar outra medida. O código de referência aparece junto à exposição. O tipo da medida e o CA, quando for EPI, constam no texto do controle.

Selecione até cinco estabelecimentos ativos da filial. O arquivo aceita até 200 linhas no total e 2 MB. **Verificar planilha** mostra as linhas a corrigir. A confirmação fica disponível por 30 minutos e aplica o lote inteiro após rever os cadastros de destino. Alterações nos cadastros exigem nova prévia. Reenviar a mesma confirmação retorna o lote já registrado. O histórico mostra autor, horário, protocolo e links para os grupos.

A API usa `/sst/api/v1/estrutura/ghe/importacoes`. Envie ao endpoint `/previa` um formulário com campos `estabelecimento` repetidos e o arquivo `planilha`. Envie o token em `previa` ao endpoint `/confirmar`. A consulta ao histórico usa a permissão operacional e o contexto da filial.

### Carteira e ações em massa de GHE

Em `/sst/ghe`, combine estabelecimento, nome do grupo, ambiente, função, projeto e situação. A busca aceita o código do GHE. A tabela mostra estabelecimentos, projetos, ambientes, quantidade de funções e trabalhadores ativos. O filtro de projeto considera os contratos vinculados ao estabelecimento e os contratos que abrangem todo o empregador. A lista permite ordenar por grupo ou estabelecimento e preserva os filtros ao voltar de uma ficha.

Marque até 20 grupos ativos na página e abra **Ações em massa**. Escolha a operação e clique em **Consultar opções**. Após marcar os itens, use **Verificar alterações** para conferir o efeito por grupo antes de confirmar.

- **Copiar GHE** replica ambientes, funções e avaliações de risco para até cinco estabelecimentos ativos da mesma filial. As funções e os ambientes externos compatíveis são reaproveitados ou cadastrados no destino. Trabalhadores e documentos emitidos ficam na origem.
- **Inserir riscos** reaproveita avaliações do inventário da filial. Um grupo que já tem o perigo na mesma categoria mantém sua avaliação.
- **Arquivar riscos** fica disponível ao administrador e mostra somente os riscos comuns aos grupos selecionados. O lote respeita ações preventivas e a necessidade de risco ativo no recorte do PGR.
- **Inserir funções** mostra as funções ativas com correspondência única em cada estabelecimento e ainda ausentes de pelo menos um dos grupos. **Remover funções** só oferece funções já comuns aos grupos. Cada grupo mantém pelo menos uma função e todos os vínculos de trabalhadores.

A confirmação protege o lote por 30 minutos, exige uma nova prévia se o cadastro mudar e registra a operação na auditoria. Reenviar a confirmação retorna o resultado anterior. As rotas da API são `/sst/api/v1/estrutura/ghe/carteira` e `/sst/api/v1/estrutura/ghe/acoes-em-massa`, com `/opcoes`, `/previa` e `/confirmar`.

### Categorias de pessoas de SST

Na carteira de **Trabalhadores**, use a navegação **Categorias de pessoas** para alternar entre trabalhadores, instrutores, profissionais de saúde, encarregados e candidaturas da CIPA.

- Em **Encarregados**, consulte os trabalhadores marcados com **Encarregado = Sim**. O cadastro a partir dessa lista traz o campo preenchido. Cadastro e edição usam o formulário de trabalhador. A classificação acompanha o vínculo daquele estabelecimento, e a entrada continua disponível em **Trabalhadores**.
- Em **Instrutores**, consulte quem foi cadastrado na categoria Instrutor e os profissionais vinculados a turmas existentes. **Novo instrutor** abre o cadastro comum de profissional com a categoria preenchida. A seção **Atuação como instrutor** permite selecionar UFs e modelos. Cada lista vazia permite todas as opções daquele critério. No detalhe, **Programar turma** abre o formulário de treinamento já com o instrutor.
- Em **Profissionais de saúde**, consulte os cadastros de Medicina e Enfermagem, com filtros por empregador, categoria, credencial e vencimento. A concessão clínica segue o fluxo de autorização da filial.
- Em **Candidaturas da CIPA**, filtre por nome, matrícula, ciclo, empregador, estabelecimento ou situação. O protocolo abre a inscrição no ciclo de origem. O retorno preserva o recorte. O cadastro e a retirada de inscrições continuam no ciclo da CIPA.

### Termo de responsabilidade por EPI

Na carteira de **Trabalhadores**, a coluna **Termo de EPI** mostra **Sem termo**, **Aguardando assinatura** ou **Assinado**. A ficha do trabalhador também abre a página do termo. Com permissões de Operações e Relatórios na filial, consulte a prévia em PDF e o histórico. O termo identifica o empregador, o estabelecimento, a matrícula e a função do trabalhador e descreve as responsabilidades de uso e conservação.

O administrador cadastra o e-mail pelo atalho da página, define a validade do convite e copia o link para o trabalhador. Quem recebe o convite confirma o acesso ao e-mail com um código, pode baixar o termo para leitura e registra o aceite. O protocolo guarda a data, o método de verificação, o resumo SHA-256 e a cópia exata do PDF assinado. O administrador pode revogar convites pendentes. A assinatura fica no vínculo correspondente e pode ser consultada após seu encerramento. Entregas e kits continuam com suas fichas e assinaturas próprias.

### Transferência de trabalhadores

Em **Trabalhadores**, o administrador com permissão de Operações abre **Transferir trabalhadores**. Na ficha de um trabalhador ativo, **Transferir trabalhador** já seleciona a origem e o trabalhador. Escolha dois estabelecimentos ativos da filial, consulte por nome ou matrícula e selecione até 25 trabalhadores na página. Informe, para cada pessoa, uma matrícula disponível na filial, a função ativa no destino e o tipo de vínculo. A admissão original é preservada dentro do mesmo empregador. Para outro empregador, informe a data da nova admissão.

Informe o motivo operacional e confira a prévia. Antes de confirmar, conclua as ordens em aberto, resolva os exames agendados ou convocados e confira as entregas de EPI pendentes de confirmação. A confirmação grava todas as transferências do lote na mesma transação. A lista do destino passa a mostrar os novos vínculos, e a origem fica arquivada com a indicação **Encerrado por transferência**. Os exames realizados, entregas de EPI, documentos, ordens e participações em GHE ficam nas fichas de origem. Use as fichas de destino para novos vínculos ocupacionais. A transferência é interna ao Tonni. O envio de eventos oficiais continua na carteira do eSocial.

Em **Histórico de transferências**, consulte protocolo, origem, destino, motivo, responsável e horário. O recibo abre as fichas anterior e nova. As duas fichas guardam o acesso ao recibo. Quem tem Operações na filial pode consultar o histórico. Confirmar exige acesso administrativo na mesma filial.

### Árvore, mapa e ambientes externos

Em **Estrutura ocupacional**, abra **Árvore ocupacional** ou **Mapa ocupacional**. Selecione o empregador e o estabelecimento. O grupo do empregador e o ambiente externo são opcionais. O administrador pode informar o grupo na ficha do cliente da filial. A ficha do estabelecimento abre diretamente as duas visões com os dados preenchidos.

A árvore abre os níveis ao selecionar o GHE e a função. O mapa mostra os grupos e as funções em quadros abertos. Em ambas as visões, consulte os setores, os trabalhadores efetivamente alocados, os riscos do GHE e os atalhos às fichas. A consulta sem filtro de ambiente externo também mostra funções e trabalhadores sem GHE ativo. O total de trabalhadores conta uma pessoa uma vez por recorte, mesmo quando participa de mais de um grupo.

**Dados da estrutura (JSON)** exige Operações e Relatórios. Selecione a estrutura inteira ou um registro para conferir o JSON. Use **Copiar JSON** para copiar o recorte exibido e **Baixar JSON** para obter a estrutura inteira selecionada nos filtros. A API usa `GET /sst/api/v1/estrutura-ocupacional` com `empregador`, `estabelecimento`, `grupo` e `ambienteExterno`. A consulta e a exportação ficam na auditoria.

Em **Ambientes externos**, cadastre nome, tipo, endereço, observações e estabelecimento. Na ficha do GHE, é possível vincular um ambiente externo ativo do mesmo estabelecimento. Retire o vínculo dos GHEs ativos antes de arquivar o ambiente. O código usa duas letras e três dígitos. **Exportar Excel** usa a seleção da tabela ou todos os ambientes do recorte quando a seleção está vazia. Cadastro e edição usam a mesma página.

### Importação de trabalhadores por planilha

Em `/sst/trabalhadores/importar`, selecione um estabelecimento ativo da filial. O atalho na ficha do estabelecimento já preenche esse campo. Baixe o modelo CSV e informe matrícula, nome, setor, função e vínculo. A data de admissão é opcional. A tela aceita CSV UTF-8 ou XLSX de até 2 MB e 200 trabalhadores por arquivo. No XLSX, use a primeira aba visível e mantenha a matrícula como texto para preservar zeros à esquerda.

A prévia mostra o número da linha e indica **Cadastrar**, **Vincular cadastro anterior**, **Sem alteração** ou o erro a corrigir. Um cadastro anterior com a mesma matrícula e nome mantém seu identificador ao receber o vínculo. Cadastros com dados diferentes devem ser revistos na ficha individual. **Confirmar importação** revalida os vínculos e grava o lote em uma transação. O mesmo envio retorna o recibo original. Se os cadastros mudarem ou a prévia de 30 minutos expirar, gere outra prévia.

O histórico em `/sst/trabalhadores/importacoes` mostra protocolo, responsável, data, totais e links para os trabalhadores. Técnicos consultam seus próprios lotes e administradores consultam os lotes da filial. O sistema guarda o resultado da confirmação e descarta a planilha enviada. A migração 15 acrescenta a tabela de importações ao SST. A API correspondente fica em `/sst/api/v1/estrutura/trabalhadores/importacoes`. `tests/crud-http.mjs` confere erros por linha, formatos, transação, concorrência e isolamento. `tests/browser.mjs` percorre a prévia e o recibo em tela estreita.

## Produção mensal e recebíveis de contratos de SST

Na carteira **Contratos e projetos de SST**, abra **Produção do mês** ou parta da ficha de um contrato ativo. Selecione a competência e gere a prévia. Ela conta exames realizados, treinamentos, inspeções concluídas e laudos publicados do empregador e do estabelecimento indicado. O recorte respeita a vigência do contrato e, no mês corrente, vai até o dia da conferência. A confirmação preserva os totais daquele recorte e a mensalidade vigente na revisão do contrato.

Use **Fechamento e mensalidade** para conferir o valor preservado e informar o vencimento. **Gerar conta a receber** cria um título por contrato e competência. A ficha do título abre a competência e oferece prévia de baixa, recebimento parcial ou total, estorno e recibo. O fechamento por mês mostra as mensalidades que ainda precisam ser lançadas e o saldo dos recebíveis no recorte. Faturamento e recebido líquido aparecem em **Relatórios** e nas exportações da filial para os perfis autorizados.

Em **Produção do mês**, a administração com acesso a relatórios pode publicar o PDF no **Arquivo digital SST**. A ficha do documento volta à mesma competência e conserva os totais conferidos. O PDF de produção contém os totais operacionais. As informações da mensalidade ficam nas telas financeiras, com permissão própria.

## Inventário de riscos, ações e PGR

Na ficha do GHE, **Registrar risco deste grupo** abre `/sst/inventario-riscos/novo`. A ficha do risco abre `/sst/acoes/novo` com o risco como origem. Os formulários de cadastro e edição das avaliações, ações e PGR usam a mesma página Razor. O inventário filtra por grupo do empregador, empregador, estabelecimento, GHE, categoria, termo, situação, CBO da função e periodicidade de monitoramento. Os quatro primeiros seletores limitam as opções seguintes conforme os vínculos cadastrados. O atalho **Inventário de riscos do estabelecimento** abre a lista já no recorte da ficha. A consulta de arquivados continua disponível para GHEs com histórico. A busca de CBO consulta as funções vinculadas ao GHE, com ou sem a pontuação do código. Informe a periodicidade na mesma tela de cadastro ou edição da avaliação. Escolha **Sem periodicidade definida** para retirar uma frequência registrada ou filtrar riscos sem frequência. A prévia da matriz usa os mesmos filtros da lista e mostra três níveis em cada eixo, com a contagem por célula e as avaliações pendentes.

Na avaliação, informe **Prioridade da avaliação** entre **Imediato**, **Curto prazo**, **Médio prazo**, **Longo prazo** e **Medida já implantada**. A lista e a matriz aceitam essa classificação em conjunto com CBO, periodicidade e situação. Em **Situação do risco**, escolha ativos, arquivados ou ambos. A prioridade é própria da avaliação. A prioridade da ação corretiva continua na ficha da ação. O PGR apresenta a classificação declarada nas novas prévias e emissões e conserva os arquivos de revisões anteriores. Na matriz padrão, as pontuações de 1 a 3 são multiplicadas. Resultados de 1 a 2 são baixos, de 3 a 4 moderados, 6 é alto e 9 é crítico.

Em **Matrizes de risco**, o administrador cadastra um nome e escolhe **Baixo**, **Moderado**, **Alto** ou **Crítico** para cada combinação de probabilidade e gravidade. Alterações criam uma nova revisão. A ficha conserva a grade de cada revisão e permite arquivar ou restaurar a matriz. No formulário compartilhado da avaliação, selecione a matriz padrão ou uma revisão disponível na filial. A avaliação conserva a revisão escolhida até que o usuário selecione outra. As cópias em lote preservam a revisão da origem. A prévia do inventário agrupa as avaliações por revisão e o PGR identifica as matrizes usadas no recorte.

Na etapa de inventário de uma ordem vinculada, selecione um risco do GHE com medida de controle cadastrada. A ordem guarda a referência, o perigo e a medida de controle daquele momento. Quando o grupo ainda não possui uma avaliação com controle informado, a etapa permite registrar os campos diretamente. O histórico permanece disponível após editar ou arquivar a avaliação.

O plano de ação tem responsável, prazo, prioridade, ação corretiva, situação e evidências. Para concluir, passe por **Em andamento** e informe a ação corretiva. Administradores atribuem ações a pessoas com permissão operacional na filial e podem reabrir, arquivar ou restaurar. Técnicos gerenciam as próprias ações. A lista e o PDF usam os mesmos filtros. Nas fichas, cada anexo mostra autor e horário, com download privado autorizado.

Em `/sst/pgr`, escolha o estabelecimento. Os filtros de grupo do empregador e empregador ajudam a localizá-lo. Selecione um ambiente externo para reunir os GHEs ativos alocados nele ou selecione um único GHE. Deixe ambos os campos vazios para usar o estabelecimento completo. As fichas de estabelecimento, ambiente externo e GHE oferecem atalhos para o cadastro. O recorte fica definido no cadastro e pode ser filtrado na lista.

Use o mesmo formulário para cadastrar e editar responsáveis, validade, data-base, descrição da revisão e inclusão do plano de ação. É possível selecionar um responsável técnico do cadastro e informar o responsável legal. A prévia e a emissão identificam o estabelecimento, os GHEs, o ambiente externo quando selecionado e a matriz padrão Tonni 3 × 3. O PGR precisa de pelo menos um risco ativo no recorte.

Em **Apresentação do PGR**, selecione uma revisão publicada de um modelo de relatório, defina as cores do ambiente e do plano de ação e adicione o logotipo da empresa ou uma capa PNG ou JPEG. O formulário também permite contar trabalhadores ativos no recorte, registrar que a avaliação psicossocial ocorreu externamente e destacar riscos sem medida no plano de ação. O PGR externo conta uma única vez cada trabalhador alocado em seus GHEs. Para o destaque, o Tonni verifica se o risco tem uma ação ativa vinculada com medida preenchida.

A prévia usa as fontes ativas. Depois de uma alteração no inventário, nos dados exibidos ou no logotipo, gere outra prévia antes de emitir. As novas emissões ficam disponíveis em PDF e Word, com número de revisão, autor e data. O histórico guarda os arquivos da revisão emitida, inclusive quando o rascunho é alterado. A emissão anterior à versão 53 permanece acessível no PDF original.

Os testes cobrem cadastro e edição, bloqueio entre empresas e filiais, ações atribuídas, evidências, seleção de risco na ordem, mudança do inventário entre prévia e emissão, concorrência e preservação dos PDFs anteriores. Em tela estreita, o navegador percorre GHE, avaliação, ação com evidência e emissão do PGR.

### Checklists, inspeções e desvios de SST

Em `/sst/checklists`, o administrador mantém os modelos de inspeção visual, de campo ou fotográfica. Informe uma pergunta por linha e marque se a evidência é obrigatória. Cada alteração efetiva gera uma revisão com autor e data. Arquivar o modelo retira a opção de novas inspeções e mantém a revisão nas inspeções existentes.

Na carteira de checklists, marque modelos individuais ou use **Selecionar todos os checklists desta página**. Use **Arquivar selecionados** no recorte de ativos ou **Restaurar selecionados** no de arquivados. Se uma das versões mudar antes do envio, confira a lista atualizada e refaça a seleção. A busca e a situação permanecem no retorno.

Em `/sst/inspecoes`, escolha o estabelecimento, o tipo, o local e o responsável. O tipo **Checklist** exige um modelo de campo. Os tipos **Visual** e **Fotográfica** aceitam um modelo do tipo correspondente. O grupo de exposição é opcional. O cadastro e a edição usam o mesmo formulário Razor. As perguntas aparecem depois de salvar a inspeção, com a revisão fixada na abertura. A conclusão exige a data da inspeção, todas as respostas do checklist e uma descrição para respostas negativas. A inspeção fotográfica exige uma imagem. A ficha arquiva e restaura o registro, mantém as evidências privadas e permite gerar PDF com permissão de relatórios.

Uma inspeção concluída com desvio abre uma ação em `/sst/acoes` com origem preservada. Se houver GHE, a ação integra a próxima prévia do PGR desse grupo. O técnico edita inspeções atribuídas a ele e pode consultar a inspeção de origem de uma ação sob sua responsabilidade. O arquivamento da inspeção exige arquivar antes as ações ativas. A migração 16 adiciona as tabelas de checklists, revisões, inspeções e evidências e mantém as referências de ações anteriores a riscos.

Em `/sst/inspecoes/painel`, selecione estabelecimento e período. A tela mostra inspeções em aberto, programadas, concluídas sem desvio e concluídas com desvio, por tipo. Programadas reúne as inspeções em aberto com data posterior a hoje, no fuso de São Paulo. Cada total abre a lista filtrada por estabelecimento, tipo, situação e período. A permissão de relatórios habilita o painel e os totais respeitam as inspeções visíveis à pessoa.

Pela lista ou pelo painel, abra **Relatório de inspeções**. Escolha o estabelecimento, o setor e o período. A seleção de checklist, tipo e situação é opcional. Ao abrir o relatório pela lista, o estabelecimento, o tipo, a situação e o período seguem para a consulta. O setor vem das funções vinculadas ao GHE da inspeção. Use **Consultar** para expandir os registros e conferir as perguntas da revisão utilizada, respostas, desvios e referências das evidências. Marque **Incluir plano de ação** para ver as ações autorizadas e filtrar sua situação. **Emitir relatório** usa o mesmo recorte em PDF, DOCX, RTF ou XLSX. A ficha mantém o download individual em PDF.

### Controle de desvios de SST

O administrador com Operações e Relatórios mantém as **Categorias de desvios** em `/sst/desvios/categorias`. Cadastre a categoria principal e abra **Cadastrar subcategoria** para preencher o vínculo de origem. Cadastro e edição usam o mesmo formulário. Arquive as subcategorias antes da categoria principal. As inspeções existentes conservam a classificação de itens arquivados.

Na inspeção, registre a não conformidade e selecione sua categoria ou subcategoria. Informe o vínculo observado e, para **Terceiro**, selecione a prestadora cadastrada quando conhecida. Ao concluir a inspeção, o desvio passa a contar no painel. Os desvios registrados sem classificação aparecem em **Sem categoria**. Cada inspeção concluída com não conformidade conta como um desvio.

Em **Metas de auditoria**, o administrador escolhe o auditor e o ano. Informe as metas mensais de inspeções concluídas e de desvios registrados. Os campos de líder, rota e estabelecimento principal identificam o recorte da configuração anual. Um mês em branco fica sem meta. O painel mostra o realizado no recorte e compara com a meta do mês completo. No agrupamento por líder, o percentual usa os auditores com meta para o indicador correspondente.

Em `/sst/desvios`, filtre por data, estabelecimento da inspeção, estabelecimento principal do auditor, auditor, líder, rota, vínculo, prestadora e classificação. Os totais de categoria abrem a lista com o recorte aplicado. O CSV completo e as exportações individuais usam os mesmos filtros. O administrador consulta a filial, e o técnico com Relatórios consulta as inspeções que possui como responsável.

### Informes de condição de risco

Abra **Prevenção → Informes de condição de risco** para registrar a ocorrência, o estabelecimento, o título e a condição observada. Os tipos do Tonni são **Condição de risco**, **Comportamento inseguro** e **Quase acidente**. Informe a medida imediata quando houver. O trabalhador e o risco do inventário são opcionais e devem pertencer ao estabelecimento escolhido.

As fichas de estabelecimento, trabalhador e risco oferecem atalhos que preenchem a origem. Salvar ou cancelar volta à ficha de origem com seus filtros. **Cadastrar informe** e **Editar informe** usam o mesmo formulário. O administrador pode arquivar e restaurar o informe. O técnico mantém os informes que registrou.

Em **Indicadores de prevenção → Painel de informes de risco**, o recorte inicial abrange 60 dias e inclui hoje. Refine por período, estabelecimento, tipo, risco ou trabalhador. O total e cada agrupamento abrem a lista de origem. O CSV respeita o mesmo recorte e as mesmas permissões. Painel e exportação exigem Operações e Relatórios.

### Acidentes e investigação de SST

Em `/sst/acidentes`, registre a ocorrência com um trabalhador ativo do estabelecimento. Selecione o tipo da ocorrência e informe a data e hora em Brasília. Se informado, o GHE deve incluir o trabalhador. O cadastro e a edição usam a mesma página. A investigação passa de **Aberto** para **Em investigação** e **Concluído**. Para concluir, informe a apuração e as medidas propostas. As evidências ficam privadas e o perfil com relatórios pode gerar a prévia em PDF.

Na lista, selecione o estabelecimento, o período, o tipo, a situação da investigação e o número de linhas por página. A coluna **Última alteração** usa a última gravação da ocorrência. Para fichas antigas, a migração usa a auditoria quando há uma alteração registrada. Use **Incluir ativos e arquivados** para consultar o histórico junto aos casos ativos. Com autorização clínica, filtre também por situação e ambiente do S-2210. **Sem evento visível** localiza ocorrências que ainda não têm evento disponível para o perfil naquele recorte. A ficha e a lista mostram links para os eventos autorizados.

Abra **Afastamentos e S-2230** para selecionar um atestado confirmado do mesmo trabalhador e estabelecimento, com início na data da ocorrência ou depois. O vínculo exige autorização clínica e acesso à ocorrência. A consulta mostra o atestado e os eventos associados. Use **Preparar início do S-2230** para conferir o início, o último dia informado no atestado e o CPF. O XML precisa corresponder ao início registrado e indicar o motivo por acidente ou doença do trabalho. Se houver término no mesmo XML, a data precisa corresponder ao atestado. Uma vez criado o evento, o vínculo permanece no histórico. [Leiautes oficiais do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/leiautes-esocial-versao-s-1-3-nt-08-2026/index.html#evtAfastTemp)

Quando o início for aceito com recibo e o XML contiver apenas o início, abra o evento e selecione **Preparar término do afastamento**. Confirme o último dia do afastamento. O formulário reaproveita o trabalhador e o ambiente do evento aceito. O novo XML informa o grupo de término. O início e o término aparecem vinculados na ocorrência, com código, revisões, protocolo e recibo próprios. Em **Protocolos e retificações**, a correção do término usa o recibo do término aceito. [Manual Web Geral do eSocial](https://www.gov.br/esocial/pt-br/empresas/manual-web-geral)

Em `/sst/acidentes/painel`, combine grupo do empregador, empregador, estabelecimento e período de ocorrência. A escolha de um grupo ou empregador restringe os seletores seguintes. Com os filtros vazios, o painel consulta toda a filial em uso dentro das permissões da conta. Cada total abre a lista com os mesmos filtros e a situação da investigação. A lista preserva o recorte ao abrir uma ocorrência, voltar e reencontrar o painel. A consulta exige Operações e Relatórios e conta apenas as ocorrências ativas que a conta pode consultar.

A investigação concluída permite abrir uma ação corretiva com vínculo à ocorrência. A ação aparece no PGR quando a ocorrência tem GHE e o PGR inclui o plano de ação. O revisor com autorização clínica pode preparar na ficha um rascunho interno do S-2210 uma única vez. O formulário guarda os dados básicos e o revisor. A emissão e a transmissão da CAT exigem o fluxo oficial, ainda pendente. A migração 17 adiciona as tabelas de ocorrências, evidências e rascunhos e preserva as origens anteriores das ações.

### Controle de EPIs

Em `/sst/epis/estoque`, o administrador cadastra um lote com equipamento, CA, identificação e validade. O estoque pertence à filial. Entradas e ajustes registram motivo, saldo, responsável e horário. A identificação do lote fica preservada quando surgem movimentos ou entregas vinculados. Para arquivar, resolva as entregas pendentes e zere o saldo em estoque.

Em `/sst/epis`, consulte entregas por trabalhador, matrícula, CA, equipamento, estabelecimento, situação ou período. Crie a entrega pela lista ou pela ficha do trabalhador. O mesmo formulário edita o registro pendente e confirma o recebimento. A confirmação guarda o recebedor, data, responsável e os dados originais do trabalhador e do lote. O saldo é baixado na confirmação. Na troca, o sistema registra a baixa do item anterior e a entrega do novo na mesma transação. Na baixa e na troca, o administrador pode devolver ao estoque um item em condição de uso de um lote ativo e válido.

Em **Kits de EPIs**, o administrador usa a mesma página para cadastrar e editar a composição por lote e quantidade. A ficha mostra disponibilidade, validade e saldo. Para entregar, selecione o trabalhador, a data e quem recebeu. A confirmação registra todas as entregas e baixa o saldo dos lotes em uma transação. Se algum lote estiver vencido, arquivado ou com saldo insuficiente, a entrega é bloqueada. O histórico preserva os componentes e o nome usados na confirmação. Cada item abre sua ficha individual para devolução ou troca. A ficha do kit em PDF exige permissão de Relatórios.

Em **Compras de EPIs**, o administrador com Operações e Financeiro registra o fornecedor, as datas, a referência e os equipamentos com CA, quantidade e valor unitário. A compra pode ser editada até o primeiro recebimento. No recebimento, informe o documento, a quantidade e um lote compatível para cada item recebido. O atalho de cadastro de lote preenche o equipamento e o CA e conserva os dados do recebimento ao salvar ou cancelar. O sistema atualiza o saldo da compra e o estoque na mesma transação. A ficha mostra o comprovante em PDF, a autoria da operação e os vínculos com os lotes. O cancelamento fecha o saldo pendente e preserva as entradas anteriores.

Na ficha do trabalhador, abra **Cadastrar ficha retroativa de EPI**. O formulário do Arquivo Digital preenche o empregador, o estabelecimento, o trabalhador e a categoria. Informe o título, a data ou intervalo coberto e selecione o PDF original. É possível registrar a ficha de um trabalhador inativo pelo mesmo atalho. Ao salvar, o sistema retorna à ficha do trabalhador. Revisões e arquivamento ficam no Arquivo Digital.

Em **Estoque de EPIs**, **Cadastrar lote** e **Editar lote** usam o mesmo formulário. Informe o CA quando houver. Para materiais sem CA, escolha **Outro material** ou **Considerar como EPI** na classificação da ficha. O estoque permite consultar as duas classes. A compra pode receber itens sem CA nos lotes correspondentes. A entrega e o kit usam o mesmo fluxo de confirmação e baixa de estoque.

Em `/sst/epis/painel`, os indicadores abrem a lista com os mesmos filtros. Em `/sst/epis/fichas`, selecione um período e os trabalhadores ou um estabelecimento. Escolha **Todos**, **Apenas EPI** ou **Apenas Outros**. A prévia e o PDF usam as entregas confirmadas no recorte, com autoria e horário do recebimento. As fichas retroativas e os protocolos de kits mistos ficam disponíveis em **Todos**. Com **Anexar fichas retroativas em PDF**, a prévia acrescenta as revisões atuais de fichas que cobrem alguma data no recorte. O PDF inclui um índice e incorpora os originais. A prévia também permite baixá-los individualmente.

Na ficha de uma entrega confirmada, inclusive de kit, abra **Assinatura da ficha**. O administrador pode cadastrar o e-mail do trabalhador pelo atalho, escolher a validade e copiar o link de convite. Ao abrir o link, o trabalhador solicita e verifica o código recebido no e-mail cadastrado, consulta o PDF e confirma o recebimento. Ele pode baixar o comprovante na mesma tela. Convites podem ser revogados antes do aceite e perdem a validade se o e-mail for alterado.

Na ficha do contrato em **Contratos e projetos**, abra **Fichas de entrega do projeto**. A emissão abre com o projeto selecionado. Também é possível escolher projeto e estabelecimento diretamente em **Fichas de entrega**, atualizar as opções e selecionar os trabalhadores com entrega confirmada no projeto. O período e o tipo de material valem para a prévia e o PDF.

Marque **Incluir entregas dos mesmos trabalhadores em outros projetos e estabelecimentos da filial** para recuperar também o histórico do vínculo atual e dos vínculos ligados por transferências registradas. A ficha apresenta o projeto e o estabelecimento de cada entrega. Fichas retroativas que não têm projeto atribuído aparecem quando o recorte inclui o histórico além do projeto e a opção de anexá-las está ativa.

Use **Considerar empregadores e estabelecimentos inativos** para incluir esses locais e seus projetos no recorte. Use **Mostrar trabalhadores inativos** para incluir vínculos arquivados dos locais escolhidos. Se o trabalhador e o local estiverem inativos, marque as duas opções. Clique em **Atualizar opções** antes de selecionar um registro arquivado. A prévia e o PDF seguem os mesmos filtros, inclusive para as fichas retroativas. O histórico por transferência continua recuperando o vínculo anterior quando a opção de outros projetos está marcada e o local de origem está no recorte de inatividade.

**Fichas assinadas de EPIs** reúne os protocolos da filial e permite filtrar por trabalhador. Na emissão da ficha por período, marque **Anexar protocolos de assinatura** para ver os comprovantes relacionados na prévia e incorporá-los ao PDF. Uma entrega conjunta gera um protocolo para o kit.

Em **Controle de EPIs → Ficha no tablet**, localize o trabalhador por nome ou CPF completo e confira a matrícula, o empregador e o estabelecimento antes de selecionar. Use **Entregar EPI**, **Entregar kit** ou **Devolver EPI** nas movimentações. O formulário mantém o trabalhador selecionado. O estoque é atualizado ao confirmar o recebimento ou devolver um equipamento em condição de uso. O administrador pode devolver o EPI de um trabalhador arquivado com entrega em uso.

O administrador configura ou remove a busca por CPF no próprio cadastro do trabalhador. O CPF é opcional e fica disponível para busca exata, com armazenamento de uma impressão criptográfica vinculada à filial. A busca por nome continua disponível para os demais cadastros.

### Treinamentos e solicitações

Informe a **UF** no cadastro do estabelecimento. Ao programar a turma, escolha o estabelecimento, o modelo e a data. A lista de instrutores considera o empregador, a vigência da credencial, as UFs e os modelos definidos na ficha do profissional. Para uma turma sem modelo ou um estabelecimento sem UF, a lista inclui os instrutores com atuação aberta no critério correspondente. Ao trocar os dados da turma, escolha novamente o instrutor se a seleção anterior ficar incompatível. O servidor confere os mesmos critérios ao salvar e preserva o vínculo registrado quando instrutor, modelo e data permanecem iguais.

Em `/sst/treinamentos/solicitacoes`, abra uma solicitação com estabelecimento, título, data desejada e observação. O administrador pode programar uma turma a partir dela. A ficha mantém os dados da solicitação original e usa o mesmo código da turma. A confirmação de presença registra quem concluiu a turma e quando.

Em **Códigos para solicitações**, o administrador com permissão de Operações emite um código de uso único para um estabelecimento ativo da filial. O formulário de emissão e de edição da validade é o mesmo. A validade pode ser de 1 a 30 dias. Copie o código na confirmação de emissão. A ficha acompanha a situação, permite revogar o acesso disponível e abre a solicitação recebida.

Em `/sst/solicitar-treinamento`, o solicitante informa o código, o nome, o treinamento desejado e, opcionalmente, a data e o motivo. O estabelecimento vem do código. O envio devolve um protocolo e cria a ficha na carteira de solicitações da filial. A ficha identifica a origem como **Portal de solicitações**. Programar a turma preserva o protocolo, o nome, a data desejada e o motivo registrados no portal.

O catálogo em `/sst/treinamentos/catalogo` reúne grupos por estabelecimento com função opcional. Os modelos fornecem sigla, título, carga horária, conteúdo e prazo de renovação. A turma guarda os dados aplicados ao ser programada. Use o mesmo formulário para programar e editar, com seleção dos trabalhadores elegíveis e envio de comprovante ou certificado externo em PDF.

Ao programar a turma, selecione um instrutor ativo da filial com credencial válida na data e vínculo compatível com o empregador. O formulário também aceita o nome de um instrutor externo. Quando houver vínculo, a ficha abre o cadastro do instrutor e o certificado mantém o nome registrado na turma.

O calendário mensal mostra turmas programadas e realizadas. A ficha do trabalhador abre o histórico em `/sst/treinamentos/pessoas`. O responsável registra a presença depois de chegar a data da turma. A conclusão preserva o resultado de cada participante. A permissão de relatórios habilita o painel, o download de anexos privados e o certificado individual das presenças confirmadas.

Em `/sst/treinamentos/portal`, o administrador da filial usa o mesmo formulário para criar e editar um curso. Escolhe um modelo ativo do catálogo, título, instrutor, nota mínima e exigência de prática. Cada aula tem título e texto ou endereço HTTPS de vídeo. A avaliação usa enunciado, três alternativas e indicação da resposta correta. Ao publicar, o portal guarda conteúdo, critérios, carga horária e renovação da versão. Alterações no rascunho e no catálogo preservam as versões usadas nas matrículas existentes.

O administrador seleciona um curso publicado, um trabalhador elegível do estabelecimento e a validade do código individual. O estudante entra pelo endereço de `/sst/treinamentos/portal/aluno`, conclui as aulas em sequência e responde à avaliação. A ficha da matrícula mostra aulas, tentativas, nota mais recente, situação, datas e prática. A renovação substitui o código anterior. O cancelamento revoga o acesso. Quando a teoria e a prática exigida estiverem aprovadas, o sistema registra a turma realizada e a presença no histórico do trabalhador. A ficha da matrícula abre a turma e, com permissão de relatórios, o certificado.

### Agenda e obrigações de SST

A agenda em `/sst/agenda` mostra mês, semana, dia e lista da filial em uso. Inspeções, treinamentos e ações com data aparecem com um link para o registro de origem. Para programar uma atividade avulsa, selecione o estabelecimento do empregador, o tipo, o dia, o responsável e, quando aplicável, o prazo e o grupo de exposição. A ficha do trabalhador abre o mesmo formulário com a convocação vinculada. O técnico mantém as atividades atribuídas. O administrador pode reabrir uma atividade encerrada, com justificativa no histórico.

Em `/sst/agenda/obrigacoes`, acompanhe prazos de atividades avulsas, ações preventivas, PGRs e PCMSOs publicados, exames, treinamentos e trocas de EPI. Os cartões abrem três faixas exclusivas das obrigações em aberto da filial atual: anteriores a hoje, de hoje até sete dias e de oito a 30 dias. Use a lista de situações para consultar os recortes acumulados, as ignoradas ou as resolvidas. O período informado filtra o prazo da obrigação. A opção **Resolvidas (90 dias)** usa a data efetiva da conclusão em São Paulo. Ações preventivas concluídas antes da adoção desse registro de data ficam em **Todas as resolvidas**.

Combine empregador, estabelecimento, grupo de exposição, responsável, tipo, período e busca. A busca aceita código, título e pessoa quando disponível. **Minha jornada** ativa **Só minha carteira** com as obrigações atribuídas ao usuário. **Todas as empresas** limpa empregador, estabelecimento e grupo da consulta da filial atual. **Atualizar agora** relê as fontes e informa o horário da consulta. A lista oferece 25, 50, 100 ou 250 itens por página. Ao ignorar ou reativar, registre o motivo. A marcação vale para o prazo atual da origem. Abra a obrigação para consultar ou atualizar o registro que determina o prazo.

Em **PGR**, informe a data real da avaliação de riscos e, quando houver, a validade da certificação do sistema de gestão de SST. A prévia mostra a revisão periódica em dois anos, ou em três quando a certificação cobre todo o intervalo. A emissão registra a data no PDF, no Word e no histórico e atualiza o prazo na agenda. Alterações que ainda estão em edição conservam o prazo da última avaliação publicada.

Em **PCMSO**, a agenda usa a data da emissão original do relatório analítico do último período. Se o programa tem publicação e ainda aguarda o primeiro relatório, a agenda exibe uma previsão de um ano a partir do início da primeira vigência publicada. O item abre o relatório anual para consulta autorizada. Os dois prazos mostram a data de referência e são atualizados na origem.

Para rever riscos após uma ocorrência, abra **Ocorrências para reavaliação** na ficha do PGR. A lista reúne acidentes e conclusões de ações preventivas aplicáveis ao recorte. Também permite registrar data, motivo e contexto, como uma mudança de processo ou uma solicitação justificada da CIPA. Use **Reavaliação de riscos por ocorrência** para localizar as pendências na agenda. Atualize a data da avaliação no formulário do PGR e, na prévia, confirme as ocorrências tratadas antes de emitir. A ficha mantém o vínculo com a revisão e permite cancelar registros manuais em aberto com justificativa.

### Profissionais, terceiros e contratos de SST

Em `/sst/profissionais`, pesquise por nome, escopo, código ou inscrição e filtre por empregador, categoria e vencimento. Alterne entre **Lista** e **Cartões**. A busca, a página e a apresentação escolhida acompanham o retorno da ficha. A permissão de operação da filial libera os formulários `/sst/profissionais/novo` e `/sst/profissionais/{id}/editar`, que usam a mesma página.

O administrador pode arquivar e restaurar pela ficha ou selecionar até 25 profissionais da página e usar **Arquivar selecionados** ou **Restaurar selecionados**. Use o filtro **Arquivados** para consultar e restaurar. Cada profissional da seleção precisa estar na filial e na versão exibida. Turmas programadas, contratos ativos, autorizações clínicas vigentes e responsabilidade por PCMSO ativo bloqueiam o arquivamento até que o vínculo seja resolvido. A restauração exige empregador ativo quando houver vínculo. Se um profissional falhar na conferência, a seleção permanece como estava.

Em **Empresas e prestadores terceirizados** (`/sst/terceiros`), selecione o empregador da filial e informe o nome do prestador e sua inscrição em CPF ou CNPJ. O código curto é gerado ao salvar. A mesma página serve para cadastrar e editar. A lista mostra a inscrição mascarada e aceita o filtro pelas quatro últimas posições. A ficha registra a consulta e mostra a inscrição completa aos usuários com permissão de operação na filial. Arquive os terceiros ativos antes de arquivar o empregador. Para restaurar um terceiro, restaure primeiro o empregador.

A ficha do prestador abre os trabalhadores vinculados e o cadastro de um novo trabalhador com o prestador selecionado. O formulário aceita um prestador ativo do empregador do estabelecimento quando o vínculo é **Terceiro**. Ajuste os vínculos dos trabalhadores ativos antes de arquivar seu prestador. Na transferência dentro do mesmo empregador, o vínculo pode ser mantido. Para um vínculo terceirizado transferido a outro empregador, selecione o prestador de destino ou indique que a nova ficha ficará sem um prestador identificado.

A ficha do prestador também abre o **Controle de EPIs** filtrado. A lista e o painel usam o prestador registrado na entrega. A ficha e o comprovante em PDF apresentam o nome gravado na entrega, inclusive se a ficha do trabalhador for atualizada depois. Entregas anteriores à migração permanecem sem prestador registrado.

Em **Convidar equipe do prestador**, o convite preenche a filial e o prestador. Para uma conta existente, selecione o prestador em **Editar vínculo** nas permissões da equipe. A conta usa a área terceirizada nesse vínculo, com cadastro e edição dos trabalhadores que ela própria registrou, anexos desses trabalhadores e documentos do prestador. As revisões preservam as regras de documentos do empregador. A inativação do vínculo revoga o acesso na próxima requisição.

Em `/sst/contratos`, pesquise pelo empregador, projeto, responsável ou código. Use os filtros para ver propostas, vigentes, futuros, vencendo em até 60 dias, vencidos, encerrados ou cancelados. `/sst/contratos/novo` e `/sst/contratos/{id}/editar` usam o mesmo formulário para empregador, estabelecimento opcional, serviços, vigência e responsável. A proposta pode ser ativada quando a vigência e os vínculos estiverem válidos. Encerramento e cancelamento registram o motivo. A ficha abre a agenda filtrada e permite iniciar o agendamento com o estabelecimento preenchido quando houver contrato ativo.

A permissão financeira habilita a mensalidade e o total de mensalidades vigentes. A permissão de relatórios libera as fotos e os PDFs do projeto. O administrador pode anexar uma foto PNG, JPEG ou WebP e um PDF no mesmo formulário, com até 3 MB por arquivo. A foto mais recente aparece na lista e na ficha. As anteriores ficam na ficha com autor, data e download. Cada consulta valida empresa e filial.

Em `/sst/contratos/negociacoes`, administradores com permissão financeira acompanham propostas por empregador, situação e etapa comercial. A carteira ordena os retornos pela data do próximo contato. A lista permite escolher 10, 25, 50 ou 100 registros por página. Na ficha, registre etapa, canal, observações e próximo contato para uma negociação em andamento. O histórico mostra quem registrou cada interação e quando.

A proposta com negociação registrada exige aceite antes de ativar. O aceite guarda os termos da revisão, incluindo empregador, serviços, vigência e mensalidade. Para mudar uma proposta aceita antes da ativação, registre a reabertura como **Em preparação** e encaminhe a nova revisão. O aceite anterior permanece no histórico. A ativação libera as rotinas de produção mensal e fechamento conforme a vigência.

### Autorizações clínicas de SST

Em `/sst/permissoes-clinicas`, o administrador com acesso clínico na filial consulta autorizações vigentes, vencidas, suspensas e revogadas. `/sst/permissoes-clinicas/nova` e `/sst/permissoes-clinicas/{id}/editar` abrem o mesmo formulário. A ficha de um profissional de Medicina elegível também abre o cadastro com o vínculo preenchido. Selecione outra conta ativa da filial, um profissional habilitado para todo o escopo da filial e a data final da concessão. A credencial vem da ficha do profissional. A revisão mostra a referência, a validade e o nome do administrador que confirma a concessão.

Confirme os dados da prévia em até dez minutos. Alterações da credencial, do vínculo ou da autorização exigem nova revisão. A revogação pede um motivo e registra a decisão. A próxima requisição volta a verificar a filial, a conta, o profissional, a credencial e a vigência, inclusive quando o titular já tem uma sessão. O campo de escopo descreve as responsabilidades aprovadas. A permissão técnica abrange as rotinas clínicas da filial.

### PCMSO, protocolos e vencimentos

Em `/sst/pcmso`, consulte os programas por estabelecimento, nome e situação, incluindo os vigentes, os que vencem em 30 dias e os vencidos. `/sst/pcmso/novo` e `/sst/pcmso/{id}/editar` usam o mesmo formulário. Defina estabelecimento, médico, vigência e recorte por grupo, função ou todo o estabelecimento. O recorte é fixado no cadastro para preservar a origem dos exames. Inclua o responsável legal, a descrição da revisão, as considerações e os protocolos com tipo, procedimento e periodicidade configurada.

Em **Apresentação do PCMSO**, escolha as cores do GHE e dos exames. A capa é opcional e aceita PNG ou JPEG de até 3 MB e 16 megapixels. Na edição, mantenha, substitua ou remova a imagem do rascunho.

Abra **Prévia do PCMSO** para conferir, na tela ou em PDF e Word, os protocolos, as considerações finais e o inventário de riscos ativos do recorte. O programa por função reúne os GHEs vinculados à função. O programa por estabelecimento reúne os GHEs ativos daquela unidade. Se o programa ou os dados da prévia mudarem, confira uma nova prévia antes de publicar. Cada nova revisão guarda o PDF, o Word, a autoria, a data e os protocolos. As revisões anteriores à versão 54 conservam o PDF original.

A agenda mostra o vencimento da última revisão publicada. Em `/sst/pcmso/protocolos`, filtre os procedimentos publicados por estabelecimento, função, tipo ou busca. Da ficha do programa, abra o planejamento, indique o dia e confira os trabalhadores do recorte. Agende individualmente ou confirme o lote da prévia. A confirmação revalida a revisão, a vigência, as duplicidades e o intervalo configurado em relação ao último exame realizado. O arquivamento do estabelecimento, do grupo, da função e do médico verifica os programas ativos vinculados.

Na confirmação do planejamento, o administrador com permissão de Operações pode marcar **Enviar a convocação aos trabalhadores com e-mail cadastrado** e informar horário de Brasília e local. A prévia indica os trabalhadores com contato. A confirmação informa quantas convocações entraram na fila e quantos trabalhadores foram agendados sem e-mail cadastrado.

Em **Conferência de exames periódicos**, o administrador com Operações e Relatórios consulta os totais por unidade, abre o recorte por trabalhador e baixa a planilha CSV. A data do último exame periódico realizado para o mesmo procedimento e o intervalo do protocolo vigente determinam o vencimento. Se houver vários protocolos, a tela prioriza o vencido mais antigo, depois os protocolos sem realização e depois a próxima data. Cada trabalhador entra em uma situação da conferência.

No rascunho do PCMSO, **Faixas de idade** aceita intervalos inclusivos, como `18-39:24, 40-65:12`. Quando o responsável publica a revisão, essas faixas valem para a conferência e o planejamento. Fora das faixas, usa-se o intervalo padrão informado. Se a regra depender da idade e a ficha estiver sem data de nascimento, o trabalhador fica sem regra aplicável para esse protocolo. O administrador registra a data no mesmo formulário de cadastro e edição do trabalhador.

Na coluna **Convocação e aviso**, defina o horário e o local de comparecimento. A unidade pode habilitar a convocação dos trabalhadores e o aviso ao empregador separadamente. Para avisar o empregador, informe o endereço autorizado. Na prévia, **Somente agendar neste lote** dispensa os dois envios. O histórico dos últimos 30 dias diferencia a convocação individual do aviso do lote, com situação, falhas e data de envio. O aviso ao empregador contém estabelecimento, data, horário, local e quantidade de agendamentos ativos.

O relatório anual em `/sst/pcmso/{id}/relatorio-anual` usa a data de realização ou agendamento para consolidar os exames vinculados às revisões. A prévia, o PDF e o Word usam o mesmo período. A publicação e a exportação exigem permissão de relatórios. Com autorização clínica, o relatório separa exames clínicos e complementares, agrupa complementares alterados por tipo e função e inclui as CATs registradas. O percentual de exames alterados usa os resultados registrados como normal ou alterado. A coluna **Sem classificação** informa quantos exames ainda aguardam resultado. O relatório compara com a edição emitida do período anterior, quando disponível. Também mostra incidência e prevalência a partir dos períodos de acompanhamento e dos casos confirmados. [NR-7, item 7.6.2](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartitaria-permanente/arquivos/normas-regulamentadoras/nr-07-atualizada-2022.pdf#page=7)

#### Emissão e histórico do relatório anual do PCMSO

O médico responsável pela revisão publicada, com autorização clínica vigente na filial e permissão de Relatórios e Operações, informa as datas até hoje e escolhe **Revisar para emissão**. O sistema localiza a última emissão de um período terminado antes da data inicial. A prévia mostra o período, a edição usada como referência, os números anteriores e atuais e as variações. Quando há relatório anterior, a discussão das variações é obrigatória. Antes da primeira emissão, os dados recalculados do mesmo período do ano anterior aparecem identificados como referência por período.

Depois de conferir a prévia, selecione **Confirmar emissão**. A confirmação é válida por dez minutos. Mudanças nos dados, na revisão, na emissão corrigida ou na referência exigem nova revisão. O histórico preserva autoria, data, revisão do PCMSO, números, discussão e arquivos PDF e Word. Para corrigir uma edição, repita as mesmas datas e informe a justificativa. A correção ganha novo código e mantém a edição anterior acessível. Cada relatório emitido conserva a referência escolhida na ocasião. [NR-7, item 7.6.2](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartitaria-permanente/arquivos/normas-regulamentadoras/nr-07-atualizada-2022.pdf#page=7)

#### CATs emitidas no PCMSO

Na ficha de um programa publicado, abra **CATs emitidas**. A lista filtra data de emissão e situação. **Registrar CAT emitida** e **Editar** reaproveitam o formulário. Selecione o empregado, a função na data da emissão e, se aplicável, o grupo de exposição. Transcreva a data oficial, o recibo, o tipo da comunicação, o tipo do evento e o CID para doença. Reabertura e comunicação de óbito pedem o recibo da CAT inicial. Confirme a origem oficial no cadastro. Ao atualizar uma comunicação retificada, abra o registro existente com o recibo da primeira emissão. Arquive entradas inválidas e restaure quando aplicável.

O relatório conta as comunicações ativas pela data oficial de emissão no estabelecimento e recorte do programa. O cadastro depende de conferência manual do recibo em produção. A rotina do eSocial em produção restrita fica fora dos totais. Nome, matrícula e recibo aparecem na carteira reservada. Prévia, PDF e Word mostram apenas os agregados. [Manual do eSocial, evento S-2210](https://www.gov.br/esocial/pt-br/documentacao-tecnica/manuais/mos-s-1-3-consolidada-ate-a-no-s-1-3-08-2026.pdf#page=239)

#### Acompanhamento ocupacional no PCMSO

Em **Acompanhamento ocupacional**, a aba **Períodos de acompanhamento** registra trabalhador, setor e função, grupo de exposição opcional, início e último dia acompanhado. Para mudança de função, encerre o período anterior e registre um novo. O mesmo trabalhador só pode ter um período ativo para cada dia. Use os intervalos documentados pelo empregador para preencher períodos históricos.

Na aba **Casos confirmados**, registre o trabalhador, o CID e a data de confirmação que constam do prontuário revisado. Quando a doença deixar de estar ativa, informe o primeiro dia nessa condição. O cadastro exige confirmação clínica e impede episódios sobrepostos do mesmo CID. Os formulários de cadastro e edição usam as mesmas páginas. É possível arquivar ou restaurar registros incorretos, com revalidação de versões e das datas.

O relatório agrupa os indicadores por setor e função. A incidência acumulada usa como base trabalhadores já acompanhados no primeiro dia, sem doença ocupacional previamente registrada. O numerador conta quem recebeu a primeira confirmação enquanto acompanhado. A prevalência usa os trabalhadores acompanhados no último dia observado, incluindo os que já tinham doença ativa antes do período. Cada pessoa entra uma vez em cada indicador, mesmo com vários diagnósticos. A tela e as exportações mostram numerador e denominador. Sem pessoas na base do cálculo, o percentual fica indisponível. O relatório do estabelecimento sinaliza casos registrados sem um acompanhamento coincidente. Quando o recorte inclui datas futuras, o cálculo vai até hoje e a comparação usa a data equivalente no ano anterior. Os resultados dependem da cobertura dos prontuários e dos vínculos registrados. [NR-7, item 7.6.2](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartitaria-permanente/arquivos/normas-regulamentadoras/nr-07-atualizada-2022.pdf#page=7) e [definições de incidência e prevalência](https://archive.cdc.gov/www_cdc_gov/csels/dsepd/ss1978/lesson3/section2.html)

### Exames, convocações e audiometria

Em `/sst/exames`, consulte os exames pendentes ou realizados por estabelecimento, grupo de exposição, tipo, período, trabalhador, matrícula, função ou protocolo. Abra o agendamento pela lista, pela ficha do trabalhador ou pela etapa de exames da ordem. `/sst/exames/novo` e `/sst/exames/{id}/editar` usam a mesma página. Cada exame inclui trabalhador, profissional, tipo, data, procedimento e origem da convocação. A alteração de data, tipo, profissional ou procedimento reabre o agendamento e mantém o histórico anterior.

A ficha permite gerar a prévia em PDF e registrar a convocação entregue pela equipe. Exames aparecem na agenda e nas obrigações com link para a ficha. Informe motivo administrativo para registrar ausência ou cancelamento. O técnico consulta seus agendamentos avulsos e os das ordens atribuídas. A emissão do PDF exige permissão de relatórios.

Em **Exames realizados**, consulte os exames lançados, realizados e em andamento, além do total de trabalhadores distintos com exame realizado. Os filtros de unidade, GHE, tipo, período e busca valem para a lista e para os indicadores. A carteira usa a data da realização quando disponível e a data do agendamento nos demais casos. As faltas e cancelamentos ficam entre os lançados. Em andamento reúne agendados e convocados.

Com permissão financeira, abra **Valor do exame** na ficha de um exame concluído. Registre o valor individual ou deixe-o em branco para retirá-lo da conferência. Atualizações pedem motivo e preservam o histórico. O painel soma o último valor registrado de cada exame realizado e mostra quantos exames ainda estão sem valor. Um valor informado de R$ 0,00 conta como registrado.

O administrador com Operações pode cadastrar, atualizar ou remover o e-mail para convocação na ficha do trabalhador. Na ficha de um exame agendado, informe horário e local e solicite o envio. O histórico exibe **Na fila**, **Enviada**, **Desatualizada** ou **Falha de envio**. A situação do exame muda para **Convocado** quando o envio é registrado. O endereço de e-mail fica disponível para quem pode gerenciar o contato naquela filial.

A realização exige autorização clínica. Em audiometria, informe a frequência e as medições de cada orelha na ficha. As medições e as anotações ficam em registro reservado. Em ordens com exame vinculado, a etapa só avança após a realização e usa a data e o tipo registrados, que alimentam o prontuário e o ASO. Ordens anteriores sem esse vínculo continuam aceitando o registro de exame pela própria etapa. Quando gerado pelo PCMSO, o exame mostra a revisão e o protocolo de origem. A migração 24 cria `sst_exame_ocupacional` e `sst_exame_audiometria`.

Na ficha do exame realizado, a equipe clínica informa se o exame foi clínico ou complementar. Para um complementar, informe o tipo realizado e, quando disponível, o resultado **Normal** ou **Alterado**. A classificação pode ser corrigida na mesma ficha, com controle de versão e registro do autor e da data. Exames anteriores podem ser classificados na mesma tela.

### Atendimento clínico e prontuário de SST

Em `/sst/clinica`, filtre os atendimentos por período, estabelecimento, situação, nome do trabalhador, matrícula, protocolo, etiqueta ou CPF. A busca por CPF usa o cadastro de busca protegido do trabalhador. Para ignorar as datas, escolha a ficha, informe o nome ou use o CPF e marque **Consultar todo o período do trabalhador**. Os indicadores e a lista seguem os filtros. A ficha do trabalhador abre o histórico reservado e o cadastro com o vínculo preenchido. `/sst/clinica/novo` e `/sst/clinica/{id}/editar` usam a mesma página para registrar data, responsável, anotações e até seis etiquetas separadas por vírgulas. O formulário aceita PDFs e imagens de até 3 MB por envio. Quando a conta tem uma autorização clínica vinculada a um profissional, o formulário usa esse profissional.

Inicie em triagem, encaminhe ao ambulatório ou à fila quando aplicável e abra o atendimento. As ações em lote encaminham os itens selecionados da página ao ambulatório, à fila ou ao atendimento, conforme a situação de cada ficha. A espera por exame, a finalização e o cancelamento ficam na ficha. Finalize com as anotações registradas. Se houver uma ordem vinculada, registre o exame ocupacional realizado na ordem antes de finalizar. O prontuário guarda a data e o tipo do exame. A etapa clínica usa a referência do prontuário e o nome do profissional no fluxo até o ASO. A carteira abre o preparo do S-2220 quando há ASO elegível e mostra os eventos vinculados por ambiente, com indicação de ASO anterior. As anotações e os anexos ficam na ficha reservada. Atendimentos finalizados ficam disponíveis para consulta e exportação. Cancelamentos exigem motivo e preservam o histórico.

Consulte as etapas clínicas anteriores pelo histórico de ordens. A exportação em PDF exige também permissão de relatórios. Consultas, downloads, exportações e alterações são auditados. A consulta abre a audiometria vinculada em sua rotina reservada e dá acesso aos atestados do atendimento. Na ficha finalizada, um administrador com autorização clínica e permissão financeira pode lançar uma cobrança para o empregador com valor, vencimento e forma prevista. A carteira **Contas a receber** registra os recebimentos e o prontuário mostra os valores a usuários com permissão financeira.

### Atestados e absenteísmo

Em `/sst/atestados`, consulte os registros por empregador, estabelecimento, grupo, trabalhador, tipo, situação e período. Abra **Registrar atestado** no painel ou **Novo atestado** na lista. Cadastro e edição usam a mesma página em quatro etapas. Busque o trabalhador por nome, matrícula ou CPF completo quando o índice de busca estiver configurado. A ficha do trabalhador e o prontuário abrem a página com a origem preenchida. Informe documento, emissão, emissor, CID e anexo quando disponíveis. Na etapa de afastamento, confira o intervalo e a opção de contabilizar os dias. A última etapa resume as informações para salvar em rascunho ou registrar.

Em rascunho, revise os dados e anexe o original em PDF ou imagem de até 3 MB por envio. A ficha permite confirmar ou cancelar com motivo. A prévia em PDF apresenta um resumo interno do registro. O original continua acessível ao perfil autorizado. A carteira de trabalhadores permite filtrar exames pendentes e, com autorização clínica, afastados hoje. O administrador com Operações pode consultar **Situação biométrica**, combinar o filtro com estabelecimento e situação do vínculo e alterar a classificação na mesma página usada para cadastrar o trabalhador. Escolha **Com biometria cadastrada**, **Sem biometria cadastrada** ou **Não informada**. A tela guarda a classificação declarada para o vínculo da filial.

Em **Indicadores de prevenção → Painel por empregador**, combine o grupo do empregador, o empregador, o estabelecimento e o período. Os totais de vínculos e estabelecimentos refletem os cadastros ativos hoje na filial em uso. Os totais de ocorrências, atestados e CATs usam o período consultado. Abra o painel de acidentes ou o de absenteísmo a partir dos totais para conservar o recorte. **Afastados hoje** abre a lista de atestados vigentes no dia. Cada CAT abre seu evento no eSocial. Os dados de atestados, afastamentos, CID e CAT exigem autorização clínica, além de Operações e Relatórios.

No **Painel por empregador**, em **Acidentes e taxas de exposição**, selecione o recorte e abra **Registrar horas de exposição**. Informe o estabelecimento, as datas, as horas efetivamente apuradas e a referência. Usuários com autorização clínica também informam dias perdidos e debitados. Para corrigir, arquivar ou restaurar uma apuração, abra a ficha pela tabela e use **Editar apuração**. A frequência e a gravidade aparecem quando a base do período estiver completa. [Operação e API](operacao.md#taxas-de-acidentes-e-horas-de-exposição-em-sst)

Em **Registros previdenciários → FAP por estabelecimento**, consulte os registros ativos ou arquivados por estabelecimento e vigência. Abra **Registrar FAP** nessa lista ou pelo **Painel por empregador** com um estabelecimento escolhido. Informe o ano de vigência, o fator, a data da consulta e, se disponível, a referência e as indicações de bloqueio ou efeito suspensivo do extrato. Operações, Relatórios e Financeiro liberam a consulta. O administrador com essas permissões pode registrar, corrigir, arquivar ou restaurar. O histórico mantém o fator, os avisos, o autor e a hora de cada revisão. [Manual de consulta do FAP](https://www.gov.br/previdencia/pt-br/assuntos/previdencia-social/saude-e-seguranca-do-trabalhador/fap/manuais/V1.4_MANUAL_DE_ACESSO_AO_FAP_atualizado_em_16.11.2026.pdf#page=6)

Em **Registros previdenciários → Benefícios do INSS**, ou pela ficha do trabalhador, registre a espécie e as datas. O número do benefício é opcional. Use o histórico para conferir as correções e as mudanças de situação. O **Painel por empregador** conta os benefícios vigentes no período e abre sua lista filtrada para quem tem autorização clínica.

Em `/sst/atestados/painel`, filtre o grupo do empregador e um período de até 731 dias e consulte dias calendário por mês, setor e trabalhador, frequência dos CIDs informados, atestados sem CID e afastados hoje. Os atalhos abrem a lista filtrada e o ranking de afastamentos. Cada dia calendário conta uma vez por trabalhador, mesmo em períodos parcialmente sobrepostos. Quando os registros do mesmo dia indicam setores diferentes, vale o setor do atestado com início mais recente. Os indicadores de dias consideram os documentos confirmados e marcados como afastamento. A média divide o total de dias pelo total de atestados confirmados no recorte. O painel, a prévia e as exportações em PDF e CSV também exigem permissão de relatórios.

Os agrupamentos por estabelecimento, função, GHE e CID principal usam a mesma contagem por trabalhador e dia. Em sobreposições, prevalece o atestado com início mais recente. Em caso de empate, prevalece o de maior protocolo. A função e os GHEs são guardados no cadastro do atestado e aparecem na ficha. Registros anteriores à implantação aparecem com a função e os GHEs identificados como não registrados. Um trabalhador em mais de um GHE contribui uma vez por dia para cada grupo registrado, enquanto o total do painel conta esse dia uma vez. O filtro por GHE usa a composição atual para selecionar trabalhadores. Cada linha de estabelecimento abre o painel filtrado pela unidade. Quando a taxa de absenteísmo está disponível, as tabelas incluem dias de trabalho perdidos e dias sem jornada. Os mesmos recortes aparecem no JSON, no PDF e no CSV.

Em **Gerenciar jornadas**, o administrador com Operações cadastra, edita, arquiva e restaura vigências por trabalhador da filial. A ficha do trabalhador também abre **Cadastrar jornada de trabalho**. Informe início, fim, dias regulares da semana e, quando houver, datas sem expediente e datas extras. Cadastro e edição usam a mesma página. Vigências ativas do mesmo trabalhador precisam ser distintas. Para mudanças de horário ou encerramento de vínculo, ajuste o fim da vigência e registre o período seguinte quando aplicável. Em transferências registradas pelo Tonni, os dias previstos da origem são considerados até a véspera da transferência e os do destino a partir da data da transferência.

O painel divide os dias de trabalho perdidos sob atestados confirmados pelos dias previstos nas jornadas do recorte. A apuração termina no dia atual quando o filtro inclui datas futuras. O resumo mostra dias previstos, dias perdidos, trabalhadores com dias previstos e dias de afastamento sem jornada cadastrada. A taxa aparece com dias previstos e acesso administrativo a todos os atestados da filial, além da autorização clínica e de Relatórios exigidas pelo painel. Use os filtros de empregador, estabelecimento, GHE, trabalhador e período para recortar a população. A busca textual e o filtro de atendimento apresentam os indicadores de atestados. A API, o CSV e o PDF usam a mesma apuração.

### SMTP das automações de SST

Em **Operação → SMTP das automações**, o administrador com Operações configura o servidor, a porta, a segurança, o usuário, a senha e o remetente da filial. Deixe a senha vazia para reutilizá-la com o mesmo servidor, porta, segurança e usuário. Se o provedor aceitar envio sem autenticação, deixe usuário e senha vazios.

Preencha **E-mail de destino** e use **Testar envio** para experimentar os valores do formulário. A fila mostra a situação e o resultado. **Atualizar resultado** mantém os campos preenchidos. **Aceito pelo servidor** indica a confirmação do relay SMTP. Use **Salvar configuração** com **Usar este servidor nos avisos de SST** marcado para aplicar o remetente à convocação de exames, aos links do arquivo digital e às solicitações de assinatura de EPI da filial. As consultas, gravações e tentativas ficam na auditoria.

### Arquivo digital SST

Em **Documentos → Arquivo digital SST**, use **Cadastrar documento** para informar título, categoria, empregador e arquivo. Estabelecimento, trabalhador e vigência são opcionais. Ao selecionar um trabalhador, use o estabelecimento correspondente. A lista permite buscar por título e protocolo, filtrar os vínculos, a categoria, a situação e a data de vigência. Contratos, PGR e fichas ocupacionais abrem a lista com o recorte de origem.

Na ficha de um prestador terceirizado, **Anexar documento** abre o mesmo formulário com empregador e prestador preenchidos. No Arquivo Digital, também é possível selecionar um prestador ativo do empregador. Esse vínculo identifica um documento do próprio prestador. A lista e o painel filtram pelo prestador e pela situação. A ficha do documento liga de volta ao cadastro de origem. Use **Editar documento** para registrar uma revisão. Deixe o arquivo em branco na edição para manter o anexo da revisão anterior.

Em **Painel de documentos**, escolha os filtros e selecione **Atualizar painel**. Cada documento conta uma vez pelo vínculo mais específico. Os números abrem a lista com os mesmos filtros e a situação selecionada. **Vigente em** filtra os documentos cuja vigência abrange a data escolhida. A situação apresentada é a do dia da consulta. O painel inclui arquivados quando a situação está em **Todas as situações**.

O cadastro e a edição usam a mesma página. Cada gravação preserva o protocolo `AD` e registra uma revisão. Na edição, deixe o arquivo em branco para manter o anterior. A ficha guarda os dados, o autor e os arquivos de cada revisão. Abra a prévia ou baixe pelo histórico. Os formatos aceitos são PDF, PNG, JPEG, WebP, TXT e CSV, com até 3 MB. O administrador pode arquivar e restaurar na ficha.

O acesso exige Operação e Relatórios na filial. O técnico edita os próprios documentos. Arquivos clínicos exigem autorização clínica, inclusive para administradores. O técnico com essa autorização consulta apenas os arquivos clínicos que cadastrou. A categoria Financeiro exige permissão financeira. Consultas, revisões, prévias, downloads e mudanças de situação entram na auditoria.

### Regras de documentos de SST

Em **Arquivo digital SST → Regras de documentos**, o administrador da filial define uma regra por empregador, categoria e vínculo. Use **Copiar regra** para reaproveitar os valores em outra combinação. As regras arquivadas mantêm a referência das revisões anteriores e podem ser restauradas.

A regra **Terceiro** se aplica aos documentos do prestador e aos de trabalhadores com vínculo terceirizado. A regra controla a obrigatoriedade e o prazo do anexo, a validade e a aprovação, conforme a configuração do empregador. Acesso aos documentos e arquivos exige Operação e Relatórios na filial, com as permissões clínicas e financeiras aplicadas às categorias correspondentes.

Escolha o vínculo **CIPA** para aplicar a regra aos documentos registrados no Arquivo digital com um ciclo do estabelecimento. A lista e o painel aceitam o filtro **Ciclo da CIPA**. A ficha do documento abre o ciclo de origem e preserva o vínculo em todas as revisões.

Ao cadastrar ou revisar um documento manual, o Arquivo digital aplica a regra ativa. Uma regra específica de **Terceiro** tem precedência sobre a regra de **Trabalhador**. O anexo exigido pode acompanhar o registro ou ser entregue no prazo configurado. A vigência usa as datas informadas, com cálculo do fim quando há limite em dias. A recorrência usa a data inicial e o intervalo em meses. A próxima renovação e a antecedência dos avisos aparecem na ficha. A central **Notificações** mostra os prazos aplicáveis ao perfil em uso.

Em **Destinatários de e-mail**, selecione as contas ativas da filial com e-mail confirmado e permissões de Operações e Relatórios. A seleção vale para as próximas revisões. O aviso de vigência ou renovação é programado para as 8h de Brasília na data calculada pela antecedência. O aviso sobre anexo pendente é programado para as 8h do prazo de anexação. Antes do envio, o sistema confere a revisão atual, a situação do documento e da regra, a seleção do destinatário e seu acesso. O e-mail informa o prazo e orienta a consulta ao Arquivo digital. O histórico da ficha mostra ao administrador a revisão, o destinatário e a situação de cada aviso.

Quando a regra exige aprovação, outro administrador autorizado pode aprovar ou devolver a revisão. Para devolver, informe o motivo. A edição após devolução cria uma nova revisão, mantendo a decisão anterior no histórico. Documentos clínicos e financeiros continuam sujeitos às autorizações próprias. Laudos publicados por rotinas específicas e fichas retroativas de EPI seguem suas etapas de origem.

### Laudos, LTCAT e PPP

Em **Documentos → Laudos, LTCAT e PPP**, escolha um tipo e identifique empregador, estabelecimento, inventário de origem, data e responsável técnico. Use um grupo de exposição para restringir o inventário. O PPP também pede trabalhador vinculado ao grupo e período da exposição. Para LTCAT, a opção de contagem acrescenta a quantidade de trabalhadores ativos no recorte. O formulário aceita responsável legal, metodologia, medições, conclusão e um modelo publicado do tipo **Relatório**.

Em **Laudo de insalubridade**, use **Cor do GHE** para destacar a origem do inventário e a identificação das avaliações. A cor é editada no mesmo formulário em que foi cadastrada. A prévia, o PDF e o Word aplicam a cor da revisão conferida. O histórico conserva o destaque dos arquivos publicados.

Em **Como funciona o PPP**, abra a carteira filtrada ou **Novo PPP**. O formulário de cadastro e edição pede a classificação BR/PDH e permite informar o regime de revezamento. A ficha, a prévia, os arquivos internos em PDF e Word e a revisão publicada apresentam os dados informados. Registros anteriores conservam o conteúdo publicado. [Orientações oficiais do INSS](https://www.gov.br/pt-br/servicos/emitir-ppp-eletronico-perfil-profissiografico-previdenciario)

Em **Capa do LTCAT**, escolha se deseja incluir o logotipo cadastrado em **Aparência da empresa**. Você também pode enviar uma imagem PNG ou JPEG de até 3 MB e 16 megapixels. Ao editar, o formulário mostra o arquivo atual e permite mantê-lo, substituí-lo ou removê-lo. A capa aparece na prévia, no PDF e no Word. Se o logotipo mudar depois da prévia, confira-a novamente antes de publicar. As revisões publicadas preservam os arquivos com a apresentação confirmada.

Use **Prévia de laudo** para conferir origem, análise, credencial e modelo. Para publicar, o administrador confirma a revisão com metodologia e conclusão preenchidas. Alterações no inventário depois da prévia exigem nova conferência. A publicação interna fixa os dados e envia o PDF à carteira do Arquivo digital. A mesma revisão fica disponível em Word. A ação **Criar revisão** usa o formulário anterior e pede uma descrição da mudança. O histórico dá acesso às revisões publicadas.

A conclusão técnica é informada pelo responsável. O Tonni registra a inscrição e a validade cadastradas e conserva a versão das avaliações utilizadas. A assinatura do laudo ocorre em etapa própria. No fluxo de PPP, o PDF interno é uma conferência dos dados ambientais. O PPP eletrônico oficial para períodos a partir de 1º de janeiro de 2023 é consultado pelo Meu INSS. [Lei nº 8.213, art. 58](https://www.planalto.gov.br/ccivil_03/leis/l8213compilado.htm) · [CLT, art. 195](https://planalto.gov.br/ccivil_03/decreto-lei/del5452compilado.htm) · [Serviço do PPP eletrônico](https://www.gov.br/pt-br/servicos/emitir-ppp-eletronico-perfil-profissiografico-previdenciario)

### Ergonomia e riscos psicossociais

Em **Prevenção → Ergonomia e riscos psicossociais**, consulte a carteira por empregador, estabelecimento, grupo, período, tipo e situação. Abra **Nova avaliação** ou **Editar avaliação** para registrar AEP, AET ou avaliação psicossocial dos fatores relacionados ao trabalho. Selecione o ambiente por grupo de exposição e informe data, responsável técnico, metodologia, participação dos trabalhadores e conclusão. Registre cada fator com categoria, condição de trabalho e ação sugerida. Probabilidade e gravidade são preenchidas juntas quando o método usar a matriz. Para preparar uma AET no mesmo grupo, use o atalho na AEP publicada. [NR-17 e orientações do MTE](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadora/normas-regulamentadoras-vigentes/norma-regulamentadora-no-17-nr-17)

Use **Prévia da avaliação** para conferir os dados. Um administrador com permissão de relatórios publica a revisão após confirmar a origem, os fatores e a conclusão. A prévia e cada revisão publicada têm PDF e Word, com modelo de relatório da empresa quando escolhido. O histórico preserva o conteúdo de cada publicação. **Criar revisão** abre o mesmo formulário com os dados anteriores.

Na AEP, use **Apresentação institucional da AEP** para escolher a cor do ambiente e anexar, substituir ou remover a capa. O formulário aceita PNG ou JPEG de até 3 MB e preserva a proporção da imagem. A prévia inclui os fatores registrados e os riscos ergonômicos e psicossociais ativos do GHE. Alterações no inventário ou no rascunho exigem nova conferência. A publicação guarda os arquivos PDF e Word da AEP institucional.

No histórico da AEP, o administrador com Operações e Relatórios pode **Registrar no Arquivo Digital**. O Tonni vincula o PDF da revisão ao empregador e ao estabelecimento de origem. O arquivo permite voltar à avaliação. O acesso é restrito ao autor ou a administradores com permissão de relatórios na mesma filial. Para registrar uma versão atualizada, publique outra revisão da avaliação.

Na avaliação publicada, encaminhe cada fator ao inventário para cadastrar um risco ou associar um existente do mesmo grupo e categoria. **Criar ação preventiva** abre o formulário com o risco, o título e a medida sugerida. Depois de informar responsável e prazo, acompanhe as ações pela avaliação. Ao emitir o PGR do grupo com ações preventivas, o sistema reaproveita o risco e a ação. [NR-1 e Gerenciamento de Riscos Ocupacionais](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadora/normas-regulamentadoras-vigentes/nr-1)

### Questionários psicossociais

Em **Prevenção → Questionários psicossociais**, pesquise por título ou protocolo e filtre por empregador, estabelecimento, grupo de exposição ou situação. A carteira mostra o início e o fim efetivos separadamente do prazo. O atalho da avaliação psicossocial abre a carteira com a avaliação selecionada. O administrador com Operações e Relatórios cadastra e edita o rascunho no mesmo formulário. Informe título, avaliação, prazo de coleta, mínimo de respostas por pergunta e até 20 perguntas sobre condições de trabalho.

Em **Pesos das respostas**, defina um inteiro de 0 a 10 para cada uma das cinco opções de frequência. O padrão é 0, 1, 2, 3 e 4. Cada pergunta que atingir o mínimo mostra sua pontuação média, calculada pela soma dos pesos das respostas válidas dividida pelo número dessas respostas. A opção **Prefiro não responder** fica fora da pontuação e do mínimo. Os pesos ficam fixos após abrir a coleta.

No detalhe de uma coleta em rascunho, use **Pesos e criticidade** para configurar cada pergunta com categoria, criticidade e tipo. **Escala** usa cinco opções de frequência, **Sim/Não** usa duas opções e **Múltipla escolha** aceita de duas a oito alternativas. Cada opção pode receber um inteiro de −10 a 10. O tipo **Texto** abre um campo opcional de até 1.500 caracteres, com peso atribuído na revisão. Filtre por categoria, tipo ou criticidade e salve uma pergunta ou todas as exibidas. **Salvar só criticidade** preserva os demais campos. A criticidade aparece no resultado coletivo junto da distribuição e da média. Se reordenar as perguntas no formulário, as configurações acompanham o texto preservado. Um texto substituído recebe a configuração padrão da escala. Depois de abrir a coleta, o detalhe permite consultar a configuração usada.

Para operar pela carteira, selecione os registros na página da lista. **Encerrar selecionados** confirma as coletas abertas juntas e invalida os códigos disponíveis. Se um item tiver mudado, revise a seleção antes do novo envio. **Exportar resultados selecionados** reúne os resultados coletivos disponíveis no CSV, mantendo os questionários identificados separadamente.

Ao abrir a coleta, use **Gerar e baixar códigos**. O CSV traz o endereço de participação e um código por linha. Distribua os códigos separadamente de listas nominais. Cada pessoa usa um código uma única vez. Nas perguntas fechadas, selecione uma opção ou **Prefiro não responder**. Nas perguntas abertas, o texto é opcional e deve se limitar às condições de trabalho. O Tonni registra a confirmação na própria página.

Encerre a coleta para apurar. O mínimo é de cinco respostas por pergunta e pode ser elevado no rascunho. **Prefiro não responder** fica fora do cálculo desse mínimo. O painel e o CSV apresentam apenas os totais das perguntas que atingiram o mínimo. Use **Incluir resultados no rascunho** para levar esses totais à prévia, ao PDF e ao Word da avaliação. A revisão publicada guarda o conteúdo conferido. O responsável registra os fatores e recomendações na avaliação antes de vincular um risco ao inventário.

Para avaliar perguntas abertas, abra **Avaliar respostas desta coleta** no detalhe ou **Prevenção → Avaliar respostas descritivas**. Selecione a avaliação e filtre por questionário, empregador, estabelecimento, grupo de exposição, categoria ou situação. Um administrador com Operações e Relatórios pode ler os textos elegíveis e atribuir um peso inteiro de −10 a 10 por resposta. **Avaliadas** permite rever o peso salvo. Depois de avaliar todas as respostas elegíveis de uma pergunta, os relatórios exibem a quantidade revisada e a média. Os textos individuais ficam na tela de revisão.

Em **Prevenção → Relatório de clima organizacional**, combine empregador, estabelecimento, grupo de exposição, avaliação e período de 30, 60 ou 90 dias ou um ano. A consulta usa a data de encerramento de cada coleta no horário de São Paulo. **Verificar** mostra os totais da filial e os resultados por questionário. Use o título para abrir a coleta ou volte pelo atalho no detalhe para consultar a avaliação. **Imprimir relatório (PDF)** e **Exportar CSV** usam o recorte exibido e o mínimo de respostas por pergunta. O relatório aceita até 100 coletas por consulta.

### CIPA e eleições

Em **Prevenção → CIPA e eleições**, busque ciclos por empregador, estabelecimento, trabalhador, código, descrição ou situação. **Abrir ciclo da CIPA** e **Editar ciclo** usam o mesmo formulário. Informe comissão, estabelecimento, edital, período de inscrições, horário da votação em Brasília, vagas e término do mandato anterior, quando houver. Antes de abrir inscrições, registre a comunicação sindical e confirme a divulgação do edital.

Registre as candidaturas e o início do trabalho no estabelecimento. Emita o comprovante de inscrição e registre eventuais retiradas antes de preparar a votação. Confira os trabalhadores elegíveis, gere os códigos individuais e distribua cada código em canal reservado. O CSV contém os códigos em texto. Na urna, cada código habilita uma cédula e vale para um único voto. Durante a votação, a ficha apresenta a participação acumulada. Se faltar quórum nos dois primeiros dias, informe a comunicação sindical ao prorrogar.

Depois do encerramento, confira a apuração e publique o resultado. Registre a data da posse, os representantes da organização, a presidência e a vice-presidência. A ficha preserva o histórico, os anexos privados e as atas em PDF. A agenda do estabelecimento mostra votação e posse. A organização mantém os comprovantes do processo e conduz comunicações externas e eventuais anulações. [NR-5 do Ministério do Trabalho e Emprego](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadora/normas-regulamentadoras-vigentes/nr-05-atualizada-2023.pdf)

Em **Arquivo digital do ciclo**, use **Cadastrar documento no Arquivo digital** para registrar um documento com empregador, estabelecimento e ciclo preenchidos. Salvar ou cancelar devolve à ficha do ciclo. **Consultar documentos registrados** abre a lista filtrada. O administrador autorizado e o responsável pelo ciclo podem consultar esses documentos. Os avisos por e-mail verificam o acesso ao ciclo antes do envio.

### Permissões e atividades críticas

Em **Prevenção → Atividades críticas**, o administrador cadastra o título, o tipo, o procedimento de referência e os controles recomendados. A ficha inicia uma permissão com a atividade e os controles preenchidos. **Permissões e atividades críticas** também aceita iniciar pela ficha do estabelecimento ou do risco no inventário. O formulário de cadastro e edição reúne local, equipe, responsáveis pela execução e pela autorização, referência da análise de risco, controles, início, validade e fim do turno em horário de Brasília.

Use **Prévia da permissão em PDF** para conferir os dados e **Enviar para revisão** para encaminhar ao administrador designado. O revisor pode devolver com motivo ou autorizar a revisão conferida. A ficha mostra se a permissão está programada, autorizada ou vencida. A revalidação exige que a vigência atual ainda esteja aberta e que a equipe e as condições permaneçam as mesmas, até o fim do turno registrado. Se as condições mudarem, o responsável cancela a autorização e encaminha uma nova permissão para revisão.

Ao encerrar a atividade, registre como o local foi entregue. O histórico conserva autor, data e PDFs da autorização, revalidação e encerramento. A **Central** apresenta as fichas, **Histórico** reúne situações encerradas, canceladas, vencidas e arquivadas e **Indicadores** totaliza por situação no recorte escolhido. O CSV segue o filtro. As permissões e os PDFs são restritos à filial e ao acesso atribuído. A equipe mantém a permissão acessível no local da atividade e confere as medidas da análise de risco. [NR-35 do Ministério do Trabalho e Emprego](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadora/normas-regulamentadoras-vigentes/nr-35-atualizada-2025.pdf)

### Canal de denúncias

Em **Canal reservado → Configuração do canal de denúncias**, o administrador da filial define o nome do canal, indica os profissionais da equipe de apuração e habilita o recebimento anônimo. A abertura exige equipe designada com permissões operacionais e autorização clínica vigentes. O link do formulário permite registrar categoria, relato e, opcionalmente, evidência em PDF ou imagem de até 3 MB. A página apresenta o protocolo e a chave reservada para acompanhamento sem login.

Em **Canal de denúncias**, filtre por protocolo, categoria, estabelecimento e situação. Use **Novo registro reservado** para registrar um relato recebido por outro meio. A prévia mostra os dados antes do envio. **Editar classificação** usa o mesmo formulário e preserva o relato original. A equipe registra notas ou evidências e pode compartilhar uma resposta pelo acompanhamento por chave. A pessoa denunciante consulta a situação e envia complementos enquanto a apuração estiver aberta.

A conclusão fica registrada no histórico reservado e o acompanhamento mostra a situação **Encerrado**. A reabertura exige justificativa. A configuração pode pausar novos relatos e manter o acompanhamento dos existentes. Os indicadores da fila totalizam o recorte escolhido e oferecem acesso às avaliações psicossociais. A organização conduz as medidas decorrentes da apuração. [Lei nº 14.457, art. 23](https://www.planalto.gov.br/ccivil_03/_ato2019-2022/2022/lei/l14457.htm#art23)

### Empregador e certificado do eSocial

Em **Empregador e certificado do eSocial**, o administrador da filial consulta perfis por nome, CPF ou CNPJ, ambiente e situação. **Cadastrar perfil** e **Editar perfil** usam o mesmo formulário. Selecione um empregador da filial, escolha o ambiente e informe inscrição do empregador, CPF ou CNPJ do transmissor, referência da credencial, representante e validade. Use **Prévia do ambiente** para revisar os dados antes de salvar. Empregador e ambiente ficam fixos na ficha criada. Crie um perfil próprio para cada ambiente usado pelo empregador.

Na ficha, use **Conferir certificado** e acompanhe o histórico. A conferência roda no servidor e registra o resultado e a versão do perfil. A ficha e a API mostram a referência da credencial. O PFX e sua senha são configurados no worker conforme o [guia de operação](operacao.md). Uma alteração ou a restauração do perfil exige nova conferência. Para enfileirar XML assinado em produção restrita, a ordem deve pertencer ao mesmo empregador e o perfil de homologação precisa estar conferido e vigente. O envio e a consulta exigem autorização clínica na filial.

### Eventos do eSocial, protocolos e retificações

Em **eSocial → Eventos do eSocial**, consulte a carteira por código, empregador, tipo, ambiente e situação. Escolha o tipo em **Preparar evento** e busque a origem do empregador. O S-2210 usa uma investigação de acidente concluída. O S-2220 usa um ASO emitido com o exame realizado e vinculado. O S-2230 de acidente usa o afastamento confirmado e vinculado à ocorrência. O S-2240 usa a revisão publicada de um PPP individual ligado às avaliações do inventário. As fichas de origem também abrem o formulário. **Editar rascunho** usa o mesmo formulário da preparação.

Em **Obrigações e vencimentos**, selecione **Preparação do eSocial** para abrir a origem ou o evento com a data de referência. O acesso exige Operações e autorização clínica na filial. O S-2240 também exige Relatórios. A carteira e as prévias exibem essa data separada da validade do ASO. Confira as orientações exibidas em casos como feriado local, óbito, afastamento recorrente ou falta da admissão para ASO admissional.

Abra **Painel do eSocial** pelo menu, pela carteira de eventos ou em **Eventos do eSocial no projeto** na ficha de um contrato. O painel usa os últimos 30 dias pela data em que o evento foi preparado. Ao selecionar um projeto, o painel aplica o empregador, o estabelecimento quando definido e a vigência do cadastro. Combine o projeto com busca, estabelecimento, período, ambiente, tipo ou situação. A lista e os totais usam a situação da revisão atual de cada evento. Abra o protocolo pela lista e use **Voltar ao painel** para retomar os mesmos filtros.

**Baixar resumo em CSV** exporta os totais por tipo e situação quando a conta também tem permissão de Relatórios. O resumo omite os dados individuais do trabalhador. Consultas e exportações são auditadas.

A API oferece `GET /sst/api/v1/eventos-esocial/{id}/termino` para preparar os dados a partir do início aceito. Informe `absenceStartId` e `absenceEndOn` na prévia, na gravação ou na atualização do rascunho. Os campos de início, origem e ambiente vinculam o término ao mesmo afastamento. A API aplica as mesmas permissões de Operações e autorização clínica da tela.

Na etapa **ASO**, informe a emissão e, quando definida pelo profissional responsável, a data de vencimento. O formulário aceita vencimento igual ou posterior à emissão. A data fica na revisão emitida, no PDF e na consulta do S-2220. ASOs sem essa data aparecem com **Não informado** na carteira.

Abra **S-2220 · ASO** para filtrar por grupo de empregadores, estabelecimento, trabalhador, médico, tipo de exame e período de emissão do ASO. Em **S-2240 · Condições ambientais**, o período filtra a data de início da exposição. A carteira mostra o ambiente, o GHE e os agentes nocivos registrados na revisão do PPP usada no evento. **Mostrar origens inativas** inclui eventos de PPPs arquivados ou de empregadores inativos na filial. **Baixar S-2240 em XLSX** aplica os filtros da tela a todas as páginas do recorte, até 10.000 eventos. A planilha traz os dados do evento e da exposição. Ela requer autorização clínica e permissão de relatórios na filial.

No **S-2220**, escolha **Enviar XMLs validados** ou **Consultar protocolos** em **Ações em massa**. Marque eventos na página ou selecione **Todos os elegíveis no recorte** para incluir outras páginas. A prévia mostra as revisões, a situação, o protocolo e o resultado da verificação. O lote aceita até 100 eventos de produção restrita e exige Operações, autorização clínica e Relatórios. Se os filtros retornarem mais, delimite o recorte. O envio revalida a origem no ASO e a assinatura. A consulta exige um protocolo em processamento. A confirmação grava uma tarefa por revisão, com auditoria e histórico na ficha. A API usa `POST /sst/api/v1/eventos-esocial/s-2220/acoes-em-massa/previa` e `POST /sst/api/v1/eventos-esocial/s-2220/acoes-em-massa/confirmar`.

Na carteira do **S-2240**, marque até 25 eventos elegíveis da página e escolha **Enviar XMLs validados** ou **Consultar protocolos** em **Ações em massa**. A prévia verifica a revisão, a situação e a conferência do certificado de cada empregador. O envio também verifica a assinatura, o leiaute e a origem no PPP. Quando um evento precisa de correção, a tabela indica o motivo por linha. A confirmação fica disponível por 15 minutos e enfileira todos os eventos após revalidar o lote. Cada revisão mantém o histórico próprio de envio e consulta. O fluxo usa a produção restrita do eSocial e as permissões de operação, autorização clínica e relatórios da filial.

A API do lote usa `POST /sst/api/v1/eventos-esocial/acoes-em-massa/previa` e `POST /sst/api/v1/eventos-esocial/acoes-em-massa/confirmar`. A confirmação repetida devolve os mesmos identificadores de fila. Uma revisão, protocolo ou conferência de certificado que mudou exige nova prévia.

Em **Trabalhadores**, filtre por **Tipo de vínculo** para consultar trabalhadores próprios ou terceiros. Com autorização clínica e permissão de relatórios na filial, selecione **S-2240 a conferir** e escolha **Produção** ou **Homologação**. A lista inclui trabalhadores com PPP individual publicado sem aceite confirmado para aquela revisão no ambiente selecionado. A ficha mostra o PPP de origem, a revisão, a situação do aceite e o atalho para consultar ou preparar o evento. Quando a situação do aceite exige conferência, a revisão permanece no filtro.

Em **eSocial → Sinalizações de S-2240**, use os filtros de empregador, estabelecimento, GHE e ambiente. A coluna de motivo mostra o aceite encontrado para a revisão publicada, e a data indica quando o PPP foi publicado. Selecione até 25 PPPs. Informe o CPF do trabalhador para cada evento novo e use **Preparar rascunhos selecionados**. O rascunho anterior ainda editável recebe a revisão publicada atual e reaproveita o CPF registrado. Clique em **Abrir evento** para conferir o resultado e prosseguir pela validação e assinatura.

Quando a condição começa em data posterior à registrada no evento aceito, **Cadastrar PPP do novo período** abre o formulário de laudo já no contexto do trabalhador. A correção de informação anterior é conferida em **Protocolos e retificações**. [Manual Web Geral do eSocial](https://www.gov.br/esocial/pt-br/empresas/manual-web-geral)

A API usa `vinculo`, `s2240-desatualizado` e `ambiente` em `/sst/api/v1/estrutura/trabalhadores`. A conferência de um trabalhador usa `/sst/api/v1/estrutura/trabalhadores/{id}/s2240`. A consulta registra auditoria sem incluir o CPF, o XML ou o recibo no resultado da conferência. A data de início da condição identifica o período no histórico do eSocial. [Manual Web Geral do eSocial](https://www.gov.br/esocial/pt-br/empresas/manual-web-geral).

Confira o CPF e a matrícula do trabalhador, o ambiente e a data da origem. A prévia mostra o CPF mascarado e o revisor. Em homologação, carregue o XML preenchido com os dados complementares em **Assinatura com certificado A1** e confirme a solicitação. Atualize a ficha para acompanhar o resultado no histórico. A mesma ficha permite validar um XML já assinado. O Tonni confere leiaute, assinatura, empregador, ambiente, CPF, matrícula e data. O histórico oferece o download autorizado do XML assinado de cada revisão. A prévia de transmissão mostra a revisão que será enfileirada. O envio em produção restrita exige uma segunda confirmação e um perfil de homologação conferido. Produção fica disponível para preparação e validação local. [Leiautes do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/documentacao-tecnica)

Em **Protocolos e retificações**, consulte o protocolo retornado para a revisão. O histórico mostra autor, data, situação, códigos, ocorrências e recibo. Para corrigir uma rejeição, informe o motivo e revise o XML em um novo rascunho. Para retificar um evento aceito, confira o recibo na prévia e use esse recibo no XML retificador. As versões enviadas permanecem no histórico. A carteira e a consulta exigem autorização clínica na filial. S-2240 também exige permissão de relatórios.

## Orçamentos técnicos em Segurança Eletrônica

Em `/seguranca/orcamentos`, o administrador com Operação e Financeiro consulta propostas por código, cliente, unidade ou situação. **Novo orçamento** e **Editar orçamento** usam a mesma página. A ficha da unidade também abre o cadastro com o cliente e a unidade preenchidos. Selecione os equipamentos ativos daquela unidade e descreva os serviços e itens do atendimento. O cliente e a unidade ficam vinculados ao orçamento salvo.

Informe o total e a validade para aprovar. A ficha guarda as decisões, datas, responsáveis e registros e permite baixar o PDF. A aprovação libera a prévia de conversão, com prazo de atendimento e técnico opcional. A confirmação mantém o orçamento como origem da ordem e o reenvio da mesma operação recupera a ordem existente. A ordem inicia pela etapa prevista no fluxo da filial.

O técnico designado vê o escopo, a unidade e os equipamentos na ordem. A etapa da unidade usa o nome e o ponto de atendimento da proposta como valores iniciais. Quando foi selecionado um equipamento, a etapa correspondente sugere seu nome e tipo. O total e o PDF do orçamento exigem os acessos da carteira comercial. A API `/seguranca/api/v1/orcamentos` aplica as mesmas permissões e validações.

A auditoria identifica cada ação na tela e na exportação, incluindo consulta, aprovação, conversão e download do PDF. A versão 17 do MySQL foi verificada em esquema vazio e na atualização da versão 16, com as unidades, instalações, ordens e ocorrências preservadas.

## Contratos de manutenção em Segurança Eletrônica

Em `/seguranca/contratos`, o administrador com Operação e Financeiro filtra por contrato, cliente, serviço, unidade e situação. **Novo contrato** e **Editar contrato** usam a mesma página. O contrato pode começar na carteira, na ficha da unidade ou em um orçamento aprovado dentro da validade ou já convertido em ordem. O formulário iniciado no orçamento traz cliente, unidade e serviço. Cada orçamento dá origem a um contrato.

O rascunho guarda a cobertura, a periodicidade mensal, trimestral ou anual e o início e o fim da vigência. O término em branco indica prazo indeterminado. A prévia em PDF pode ser revisada antes da ativação. As ações de ativar, arquivar, restaurar e encerrar registram motivo, autor, data e hora. A ficha e o PDF mantêm os dados contratados após a ativação.

Na ficha do contrato ativo, **Cadastrar plano preventivo** usa a unidade, a periodicidade e os sistemas cobertos. Informe o checklist, o técnico e a primeira data. O plano aparece na ficha do contrato. A programação valida a vigência e o horário do responsável, cria a visita na agenda e permite gerar a ordem atribuída. O encerramento bloqueia novas visitas pelo plano e mantém as visitas já registradas. Os vínculos e as permissões também são conferidos em `/seguranca/api/v1/contratos` e na API de preventivas.

## Recebíveis e cobrança em Segurança Eletrônica

Em `/seguranca/contas-a-receber`, **Nova cobrança** abre o mesmo formulário usado por **Editar cobrança**. Selecione uma ordem concluída ou um contrato ativo. O Tonni recupera o cliente e a unidade vinculados. Em uma ordem sem unidade monitorada registrada, selecione a unidade do cliente. O formulário pode partir diretamente da ficha da ordem ou do contrato. A ordem admite uma cobrança e o contrato admite uma por mês de emissão dentro da vigência.

Informe a emissão, o valor, o primeiro vencimento e as parcelas, quando aplicáveis. **Revisar cobrança** apresenta os dados da origem e os vencimentos antes de gravar. A edição preserva origem, cliente, unidade e emissão. A baixa parcial ou total tem prévia e recibo em PDF. O estorno registra um lançamento de sinal contrário e atualiza o saldo. A lista e o CSV recuperam a origem e a situação do mesmo registro.

O relatório consolida faturamento pela data de emissão e recebimentos líquidos pela data da baixa ou do estorno. O cadastro e a edição exigem administrador com Operação e Financeiro. A consulta, a baixa, o estorno e a exportação conferem a permissão financeira e a filial autorizada.

## Planejamento de ordens avulsas em Segurança Eletrônica

**Iniciar operação** e **Editar operação** usam o mesmo formulário. Em **Planejamento do atendimento**, informe a data e hora da solicitação, a duração prevista e as observações internas. Você pode registrar uma estimativa entre 15 e 480 minutos antes de agendar a visita.

Para agendar, o administrador informa a data e hora combinadas, a duração, o técnico e uma unidade monitorada do cliente. O sistema instalado é opcional e pode vir do equipamento selecionado. Ao escolher um modelo de checklist, use um sistema compatível. A agenda impede sobreposição para o mesmo responsável e preserva a revisão do checklist durante o reagendamento da mesma visita. A janela deve terminar até o prazo da ordem. O modo de campo e o relatório técnico usam o checklist vinculado.

A agenda abre a ordem vinculada e oferece **Editar planejamento na ordem**. Para desmarcar a visita, use **Cancelar o agendamento ao salvar**. A agenda registra a situação **Cancelada** e a estimativa continua disponível na ordem. A alteração da janela é permitida antes da confirmação do checklist. Uma ordem já agendada preserva o cliente no histórico da visita.

O relatório pode filtrar pela data de abertura, de solicitação, de agendamento ou do primeiro checklist. Mostra o horário vigente e a duração prevista. Após o cancelamento, a ordem continua disponível pelo filtro de solicitação, com a estimativa. As observações internas ficam na ficha da ordem.

## Ficha principal de clientes em Segurança Eletrônica

No cadastro ou na edição, selecione **Pessoa física**, **Pessoa jurídica** ou **Pelo documento**. O CPF ou CNPJ é opcional. Quando informado, deve corresponder ao tipo escolhido. **Pelo documento** usa o CPF ou CNPJ já registrado para classificar a ficha. Se não houver documento, a classificação aparece como **Não informado**. O tipo explícito acompanha a mesma ficha de cliente nas filiais da empresa.

Em **Situação na filial**, escolha **Ativo** ou **Inativo** ao cadastrar ou editar. O cadastro começa em **Ativo**. O cliente inativo continua na lista **Inativos (arquivados)** e pode ser editado ou reativado. A escolha afeta o vínculo da filial em uso. O cadastro iniciado por uma nova ordem exige cliente ativo. Uma ordem existente conserva seu vínculo mesmo quando o cliente fica inativo.

O formulário de cadastro e edição tem **Nome fantasia**, **Telefone**, **WhatsApp** e **Observações**. O nome fantasia acompanha o cliente na empresa e aparece na lista, na ficha e na busca por nome. Ao criar um vínculo de um cliente existente em outra filial, o Tonni usa o nome fantasia já registrado. Use a edição da ficha para alterá-lo.

Telefone, WhatsApp e observações ficam na filial em uso. No WhatsApp, informe DDD ou código internacional. Para limpar um campo, deixe-o em branco e salve. No cadastro inicial, informe a referência em texto ou use **Endereço detalhado da filial**. Ao preencher os detalhes, informe logradouro, número, cidade e UF. CEP, complemento e bairro são opcionais. O Tonni grava a ficha e o endereço juntos. Se o campo de referência estiver vazio, o Tonni usa o logradouro e o número. Você pode editar o endereço em **Endereços da filial** e copiá-lo, com o complemento, ao cadastrar uma unidade monitorada.

## Filtros de clientes em Segurança Eletrônica

Na lista **Clientes**, procure pelo **nome, razão social ou nome fantasia**, pelo **CPF** ou pelo **CNPJ**. O campo de nome pode ser combinado com um dos documentos. Digite os primeiros dígitos ou o número completo, com ou sem máscara. A lista indica o tipo escolhido ou o tipo identificado pelo documento e separa clientes ativos e arquivados. A coluna **Cidade** e a ficha mostram cada cidade e UF uma vez, a partir dos endereços ativos na filial em uso. Para cadastrar ou corrigir um município, abra **Endereços da filial** na ficha do cliente. Quando a filial só tem o endereço de referência ou tem apenas endereços arquivados, aparece **Cidade não cadastrada**.

Ao voltar da ficha ou de um formulário, a lista conserva os campos preenchidos. Ao salvar o cliente em outra situação, a ficha abre com a primeira página da nova situação. Ao arquivar ou restaurar pela lista, a situação selecionada é preservada. Quando a alteração remove o último cliente da página, a lista volta uma página. Use **Limpar filtros** para voltar à lista de ativos sem filtros.

## Importação de clientes em Segurança Eletrônica

Na lista **Clientes**, abra **Importar clientes** e baixe o modelo CSV ou Excel. Informe nome e endereço em cada linha. Documento, contato e e-mail são opcionais. Envie até 200 linhas de dados em um arquivo de até 1 MB. Use CSV em UTF-8 ou a primeira aba visível do XLSX, com a coluna de documento formatada como texto.

A prévia indica, por linha, se o sistema vai cadastrar, vincular à filial, manter o registro existente ou exigir correção. A confirmação grava o lote, conserva os dados das fichas existentes e abre um comprovante com protocolo, autor, data e links para as fichas. O administrador consulta o histórico da filial. O técnico com permissão de Clientes consulta os próprios lotes. O cliente gravado fica disponível no cadastro de unidades monitoradas.

## Equipamentos no cadastro inicial do cliente

No cadastro de um cliente ativo, use **Adicionar equipamento** para incluir até dez itens. Para cada item, escolha o tipo de sistema e preencha os mesmos campos técnicos do cadastro avulso. **Usar endereço do cliente** copia os detalhes informados na ficha. **Informar outro endereço** permite preencher o local da instalação. Remova os itens que não serão cadastrados e salve o cliente. Equipamentos no mesmo local e do mesmo tipo compartilham a instalação e o sistema criados no envio. Se houver um erro, corrija o equipamento indicado e salve novamente. Cliente e equipamentos entram juntos no sistema.

## Cadastro de equipamento pela ficha do cliente

Em **Clientes**, abra a ficha e selecione **Cadastrar equipamento**. Escolha a unidade monitorada e o sistema instalado. O endereço exibido acompanha a unidade escolhida. Se houver só uma unidade com um único sistema, ambos vêm selecionados. Use **Equipamentos do cliente** para consultar a lista filtrada.

Se faltar unidade, escolha **Cadastrar unidade monitorada**. O formulário traz o endereço de referência da ficha. Em **Endereço a copiar**, também é possível escolher um endereço ativo do cliente na filial atual. Clique em **Copiar endereço do cliente**, confira os dados e salve a unidade. Se ela ainda não tiver sistema ativo, use **Cadastrar sistema nesta unidade**. Ao salvar o sistema, o cadastro de equipamento é retomado com ambos os vínculos preenchidos. O equipamento aparece na lista do cliente e sua ficha abre a unidade e o sistema selecionados.

## Campos de equipamentos em Segurança Eletrônica

Em **Campos do equipamento**, o administrador da matriz marca quais dados técnicos a empresa exige no cadastro e na edição. A publicação vale para suas filiais. Unidade monitorada, sistema e nome são sempre obrigatórios. Ao abrir um formulário depois de uma mudança, os campos obrigatórios aparecem com a regra atual. A ficha conserva seu código e o registro da revisão aplicada no último salvamento.

Na ficha da unidade monitorada, informe o endereço detalhado quando disponível. O equipamento usa o cliente e o endereço dessa unidade e registra seu ponto de instalação, como **Armário CFTV**. O mesmo formulário cadastra e edita equipamento. A lista aceita busca por nome, série, fabricante, marca ou modelo. Combine a busca com cliente, unidade monitorada, sistema e situação. **Todos** reúne ativos e arquivados. Quando o equipamento está ativo, a ficha abre ocorrências, visitas e planos com o equipamento selecionado. A ficha oferece **Arquivar** e **Restaurar**. O mesmo formulário oferece **Ativo** e **Inativo** também no cadastro pela ficha do cliente. Equipamentos inativos conservam o código, o histórico e os vínculos de ordens e ocorrências existentes. Para reativar, a unidade e o sistema precisam estar ativos. Ao salvar com uma situação fora do filtro atual, a ficha abre com o recorte correspondente. O filtro **Todos** permanece selecionado.

## Equipamentos da ordem em Segurança Eletrônica

O cadastro e a edição da ordem usam o mesmo formulário. Escolha o equipamento principal e marque os demais equipamentos atendidos. A lista acompanha o cliente escolhido e a unidade da visita ou ocorrência quando vinculada. O equipamento principal aparece uma vez. Cada adicional conserva o código, o nome, o número de série e a unidade registrados na seleção.

Em **Configuração → Equipamentos nas ordens**, o administrador da matriz define se o técnico pode alterar a seleção nas ordens atribuídas. A regra vale para as ordens abertas com essa revisão. Quando a visita está agendada, a alteração do equipamento principal segue as permissões de agendamento. Após a confirmação do checklist, a seleção fica disponível para consulta na ficha, no relatório e no PDF técnico.

Na mesma tela de configuração, **Permitir serviços sem equipamento vinculado** define se uma nova ordem pode registrar um serviço sem equipamento. Com a opção ativa, a etapa **Central ou equipamento** pede a confirmação **Atendimento sem equipamento**. O registro aparece na ficha, no modo de campo e no relatório técnico. Com a opção desativada, a ordem com serviços exige um vínculo e o orçamento precisa ter ao menos um equipamento aprovado para gerar a ordem. Ordens anteriores conservam a regra da revisão em que foram abertas.

## Serviços e itens avulsos da ordem em Segurança Eletrônica

Em **Serviços técnicos**, o administrador cadastra, edita, arquiva e restaura serviços da filial. O cadastro e a edição usam o mesmo formulário. A lista permite buscar por código ou nome. Na ordem, selecione os serviços previstos para o atendimento. O histórico conserva o código, o nome e a descrição registrados na seleção, inclusive após edição ou arquivamento no catálogo.

Em **Itens avulsos do checklist**, inclua as verificações específicas da ordem e marque as respostas obrigatórias. O técnico responde **Sim**, **Não** ou **Não se aplica** junto ao checklist da visita, na ficha ou no modo de campo. Um item opcional pode ficar em branco. As perguntas ficam registradas após a confirmação do checklist. O relatório técnico mostra os serviços previstos e as respostas registradas. Movimentação de peças e cobrança usam suas respectivas telas.

## Relatório de ordens em Segurança Eletrônica

Em **Relatórios → Relatório de ordens de serviço**, selecione filial, período, situação, tipo e técnico. A referência de data pode ser a abertura ou o primeiro checklist aceito. Uma ordem sem checklist aparece pelo recorte de abertura. Os indicadores e os agrupamentos por técnico, cliente, tipo e equipamento usam os mesmos filtros da lista. Excel e PDF incluem todas as ordens do recorte, inclusive as das outras páginas.

Ao iniciar ou editar uma ordem avulsa, informe o tipo e, quando aplicável, selecione um equipamento do cliente. Ordens abertas pela agenda ou pela triagem usam os dados da visita ou da ocorrência. O relatório conserva equipamentos arquivados e o vínculo com a ordem anterior de uma ocorrência reaberta. As ordens avulsas antigas sem tipo registrado aparecem como **Sem classificação**.

## Tempos da visita em Segurança Eletrônica

Em **Tempos da visita**, no menu lateral, o administrador com Operações escolhe **Desativado**, **Opcional** ou **Obrigatório** separadamente para execução e deslocamento. A configuração vale para as novas ordens da empresa. Cada ordem mantém a revisão que usava ao ser aberta.

No checklist da ordem ou no modo de campo, o técnico atribuído informa os minutos efetivos. A execução aceita de 1 a 1.440 minutos. O deslocamento aceita de 0 a 1.440 minutos, com zero indicando que não houve deslocamento. Um campo opcional deixado em branco fica sem registro. No modo de campo, os valores entram na fila junto com a confirmação do checklist.

O relatório de ordens mostra a duração prevista da visita agendada, a execução registrada e o deslocamento registrado em colunas próprias. A lista, a API, o Excel e o PDF usam o mesmo recorte. Os totais mostram quantas ordens registraram cada tempo e a soma em minutos. O relatório técnico de visita inclui os tempos confirmados no checklist.

## Entrega do relatório técnico em Segurança Eletrônica

Na etapa **Relatório e encerramento**, registre a conclusão e aguarde a aprovação configurada para a ordem. Em **Relatório técnico de visita**, confira a prévia, emita o PDF e abra **Entrega do relatório** no histórico de emissões. A entrega permanece vinculada a esse PDF e à revisão registrada na ordem.

Para registrar uma entrega presencial, informe quem recebeu, confira a prévia e confirme. Um técnico com Operações pode registrar o recebimento das ordens atribuídas a ele. Para enviar por e-mail, um administrador com Operações e Clientes seleciona um e-mail ativo do cliente da filial e confirma na prévia. O histórico mostra responsável, data, canal, situação e validade do acesso. O contato de e-mail aparece mascarado no histórico. **Revogar link** impede o acesso ao PDF ou cancela a solicitação ainda na fila.

Em **Envio automático de relatório**, o administrador pode ativar o envio após a conclusão efetiva da ordem na filial. A configuração usa o e-mail principal do cliente. Se esse e-mail estiver ausente ou inválido, a ordem conclui e o relatório permanece disponível para emissão e entrega manual. O destinatário recebe um link válido por sete dias. [Operação do envio](operacao.md#entrega-do-relatório-técnico-de-segurança-eletrônica)

## Áreas, pragas e pontos em Dedetização

Use `/dedetizacao/areas-pragas` para cadastrar áreas atendidas, pontos de monitoramento e pragas-alvo. Informe cliente, local, categoria, nome, identificação e descrição. Na ficha da área, abra **Novo ponto da área** ou **Nova praga-alvo da área**. O formulário herda cliente e endereço e volta à área após salvar. Cadastro e edição usam a mesma página. A identificação precisa ser única na categoria, no cliente e no local de origem. O administrador arquiva e restaura os cadastros depois de conferir os vínculos ativos e as inspeções em rascunho.

Em `/dedetizacao/mip`, consulte as inspeções por cliente, área, ponto, evidência, situação e período. Inicie uma inspeção pela lista, pela ficha do ponto ou pela ordem de serviço. Se a origem for uma ordem, o ponto precisa pertencer ao cliente atendido, e o formulário volta à ordem após salvar. Informe data, evidência, providência e, quando aplicável, a praga-alvo do catálogo ou um relato livre. A ficha guarda os nomes usados na inspeção para consultas futuras.

A edição fica disponível durante o rascunho. Depois da confirmação, o administrador pode revisar a providência ou cancelar a inspeção com motivo. O técnico pode consultar a evolução dos pontos nas inspeções próprias avulsas e nas ordens atribuídas a ele. O resumo em PDF exige permissão de relatórios e registra o acesso em auditoria. A ordem e as etapas **Aplicação** e **Retorno** dão acesso à consulta das inspeções vinculadas.

A migração 13 de Dedetização acrescenta `dedetizacao_manejo_cadastro` e `dedetizacao_manejo_inspecao`. Execute a migração e aplique as concessões de serviço antes de atualizar a instância de Dedetização. Os testes de HTTP verificam vínculos, edição concorrente, autorização e histórico. Os testes de navegador cobrem cadastro e edição em página inteira, retorno à origem e evolução do ponto.

## Produtos, lotes e aplicações em Dedetização

Em `/dedetizacao/produtos`, consulte os lotes por produto, depósito, protocolo, validade ou situação. A ficha do produto em **Cadastros** permite cadastrar um lote com a origem preenchida. Cadastro e edição usam a mesma página. Produto, lote, depósito e unidade identificam o estoque. Informe validade e fornecedor quando disponíveis. O administrador pode anexar fichas de referência em PDF ou imagem de até 3 MB. Os arquivos ficam privados e o acesso registra auditoria.

Em **Movimentar lote**, informe entrada, saída avulsa ou o novo saldo contado. A prévia calcula o saldo previsto. A confirmação revalida o saldo e a versão. O histórico conserva quantidade, saldo, motivo, autor e horário. Lotes podem ser arquivados com saldo zero. O técnico consulta o saldo e as baixas vinculadas às ordens atribuídas a ele.

Na etapa **Aplicação e evidências** das novas ordens, informe os protocolos do lote e do ponto, a data da aplicação e a quantidade registrada. Método, observações e evidência podem ser incluídos. A prévia confere o saldo e a validade na data informada. Com aprovação pendente, a baixa ocorre somente quando a etapa é aprovada. A conclusão grava a baixa e a etapa juntas, inclusive no modo de campo. O reenvio retorna o resultado gravado. A ficha liga a movimentação à ordem. O certificado usa os dados registrados na aplicação.

A migração 14 de Dedetização acrescenta `dedetizacao_manejo_lote`, `dedetizacao_manejo_movimento`, `dedetizacao_manejo_lote_arquivo` e a indicação de estoque na ordem. Ordens abertas antes da migração conservam a definição de aplicação usada na abertura.

## Agenda e retornos em Dedetização

Em `/dedetizacao/visitas`, consulte os compromissos por dia, semana, mês, lista ou situação. Os filtros aceitam técnico, cliente, local, contrato e protocolo. Use **Agendar visita** para abrir uma ordem com o cliente e o técnico escolhidos. Na etapa **Agenda e rota** de uma ordem existente, o mesmo formulário já traz cliente e local. Cadastro e edição usam a mesma página. A remarcação valida sobreposição para o técnico na filial e atualiza o prazo e a atribuição do atendimento na ordem.

Em `/dedetizacao/retornos`, escolha uma ordem com certificado registrado ou use **Programar retorno** na própria ordem. A ficha preserva o local, a referência do contrato, o motivo e o resultado anterior. O resultado pode vir da aplicação, da inspeção de manejo selecionada ou do texto informado. O retorno aparece na agenda da filial. Se houver visita vinculada, a etapa da ordem usa a data agendada.

O técnico consulta e conclui as visitas atribuídas. O administrador pode remarcar ou cancelar uma visita agendada. A ficha registra hora, resultado, autor e histórico das mudanças. A partir de uma visita realizada com periodicidade registrada no contrato, **Agendar próxima pelo contrato** sugere a próxima data e traz o resultado da visita anterior. O administrador confirma o novo horário. O sistema impede dois ciclos ativos para a mesma visita de origem. A filial só pode ser arquivada após concluir ou cancelar suas visitas agendadas.

A migração 15 acrescenta `dedetizacao_manejo_visita` e as referências à ordem, ao cliente, ao técnico, à inspeção e à visita anterior.

## Roteiro de visitas, veículos e equipes em Dedetização

Em `/dedetizacao/veiculos`, cadastre a identificação, o tipo, o responsável, a disponibilidade e as observações. Nas equipes, inclua os demais membros habilitados da filial. Cadastro e edição usam o mesmo formulário. A ficha permite arquivar ou restaurar o recurso. Um roteiro programado protege a disponibilidade e a composição da equipe usadas na programação.

Em `/dedetizacao/rotas`, escolha data, equipe e, quando necessário, veículo. Consulte as visitas da data e informe os protocolos em ordem de horário, um por linha. O atalho **Programar roteiro desta visita**, na agenda, preenche a data e a primeira parada. A prévia confere horários, disponibilidade e equipe antes da confirmação. A etapa da ordem usa o número da parada vinculada.

O administrador pode corrigir a sequência até a primeira visita realizada. A ficha guarda as sequências na auditoria. O técnico consulta apenas suas paradas. O registro de resultado de cada visita atualiza a situação no roteiro. O administrador conclui o roteiro após todas as visitas ou cancela com motivo. Para remarcar ou cancelar uma visita vinculada a roteiro programado, retire-a do roteiro antes.

A migração 16 acrescenta `dedetizacao_manejo_recurso`, `dedetizacao_manejo_recurso_membro`, `dedetizacao_manejo_roteiro` e `dedetizacao_manejo_roteiro_parada`. Ela usa vínculos por empresa e filial com os recursos e as visitas.

## Oportunidades e orçamentos em Dedetização

Em `/dedetizacao/oportunidades`, o administrador com permissão operacional acompanha os contatos por situação, origem, cliente e local. A ficha usa um cliente ativo da filial e guarda contato local, demanda, praga-alvo e próxima ação. Cadastro e edição usam o mesmo formulário. É possível registrar a perda com motivo e reabrir uma oportunidade. Um orçamento em aberto precisa ser encerrado antes de registrar a perda.

Em `/dedetizacao/orcamentos`, administradores com permissão financeira criam propostas avulsas ou a partir de uma oportunidade. Quando há uma origem, os dados iniciais vêm dela e a gravação retorna à ficha com o orçamento vinculado e os filtros preservados. A proposta guarda serviços, local, periodicidade, valor e validade. A ficha oferece PDF privado, prévia de aprovação e registro do aceite, da reprovação ou do cancelamento. Depois da decisão, os dados comerciais aprovados ficam preservados para consulta. A justificativa permanece na ficha protegida.

Com o orçamento aprovado e vigente, informe prazo inicial e técnico para conferir a prévia de conversão. A confirmação abre uma única ordem de contratação mesmo em caso de reenvio. As etapas da ordem reutilizam o local, o valor, o aceite e o escopo aprovados. A periodicidade mensal, trimestral ou semestral usa respectivamente 30, 90 ou 180 dias na agenda. O serviço único não gera intervalo recorrente. As etapas, a revisão do contrato e as aprovações da filial seguem o fluxo configurado. A confirmação da etapa de contrato atualiza a oportunidade para **Contratada**.

A migração 17 acrescenta `dedetizacao_manejo_oportunidade` e `dedetizacao_manejo_orcamento`, com vínculos por empresa, filial e cliente. O funil e os orçamentos servirão de fonte para o relatório comercial consolidado.

## Contas a receber e inadimplência em Dedetização

Em `/dedetizacao/operacao/recebiveis/{id}`, a etapa de cobrança usa o valor aprovado como sugestão quando a ordem veio de orçamento. Informe valor positivo e vencimento para gerar o título junto com o registro da etapa. A forma prevista é opcional. O título guarda a referência da ordem e do certificado. Para ordens antigas fechadas com cobrança no histórico, use **Gerar conta a receber desta ordem**. O reenvio usa o título já vinculado.

Em `/dedetizacao/contas-a-receber`, o administrador com acesso financeiro e operacional cadastra a cobrança de uma visita recorrente concluída. O cadastro iniciado pela ficha de visita traz cliente, contrato e competência, com o valor do orçamento como sugestão quando disponível. Ao salvar, a ficha da visita passa a abrir a cobrança da competência. O período da primeira cobrança corresponde ao mês do registro do certificado. As cobranças seguintes usam o mês da visita recorrente realizada. A mesma competência admite um título por contrato, inclusive quando a cobrança foi cancelada.

Cadastro e edição da cobrança por contrato usam o mesmo formulário. A origem fica fixa após a gravação. **Parcelar cobrança** permite ajustar vencimentos e valores até o primeiro recebimento registrado. A **Prévia de baixa** calcula o saldo após o valor informado. A confirmação revalida saldo e versão e grava recebimentos parciais ou totais. A ficha mostra histórico, recibo privado em PDF, estorno e cancelamento quando todo recebimento tiver sido estornado. Uma cobrança cancelada pode ser restaurada.

Em `/dedetizacao/inadimplencia`, compare saldos em aberto nas faixas de 1 a 30, 31 a 60, 61 a 90 e mais de 90 dias. Busca, categoria e intervalo de vencimento valem para a lista, os totais e o CSV. No relatório geral de faturamento, a cobrança da ordem entra uma vez no fechamento e as cobranças por competência entram pela data de emissão. Cancelamentos retiram o valor dos totais.

A migração 18 acrescenta `dedetizacao_conta_receber`, `dedetizacao_conta_receber_parcela`, `dedetizacao_conta_receber_baixa` e `dedetizacao_manejo_recebivel_origem`. Nos testes HTTP, `TONNI_QA_PEST_SCHEMA` e `TONNI_QA_PEST_MYSQL` habilitam o cenário histórico de competências distintas em um esquema `tonni_qa_`.

## Equipamentos e EPIs em Dedetização

Em `/dedetizacao/equipamentos`, o administrador cadastra cada item pela identificação, tipo, responsável, próxima revisão e observações. A lista aceita busca por protocolo, identificação ou responsável e filtros de tipo, situação e pessoa. Cadastro e edição usam o mesmo formulário de página inteira. O tipo é preservado na edição. O responsável deve estar habilitado para operação na filial.

Na ficha, registre a data e o resultado de uma revisão. Informe o motivo ao bloquear o item. A situação bloqueada ou a revisão vencida impedem a retirada. Para atualizar um prazo já vencido, registre uma revisão. A ficha mantém as revisões anteriores com autor, data, resultado e próximo prazo. Ações de arquivamento e restauração preservam o histórico.

Em **Equipamentos e EPIs da ordem**, a partir da ordem ou das etapas de atendimento, retire itens disponíveis para uma ordem aberta e atribuída. O administrador também pode cadastrar e retirar um item no mesmo envio, retornando à ordem com o vínculo já gravado. O técnico retira itens sob sua responsabilidade para suas ordens e devolve os itens retirados para ele. Cada item pode ficar em uso em uma ordem por vez. A devolução registra autor, data, hora e observações, e pode bloquear o item até a revisão. Enquanto houver retirada em aberto, o cadastro mantém o responsável e a ordem mantém cliente e técnico. A ordem pode ser concluída, e a devolução fica disponível antes do arquivamento.

A migração 19 acrescenta `dedetizacao_manejo_equipamento`, `dedetizacao_manejo_equipamento_revisao` e `dedetizacao_manejo_equipamento_uso`, com vínculos por empresa e filial.

## Laudos, contratos e documentos digitais em Dedetização

Em **Emitente e licenças**, o administrador da filial informa a razão social, o CNPJ, os contatos, o endereço, o representante legal, o responsável técnico e o registro profissional. Pode incluir licença sanitária e validade, licença ambiental, URL HTTPS para validação e código de autenticidade. Use a mesma tela para atualizar. O campo de CPF fica vazio após salvar e a opção de remoção indica que existe um CPF cadastrado. Quando trocar o representante, substitua ou remova o CPF anterior.

As prévias e novas emissões de certificados, contratos, laudos e termos de vistoria usam os dados técnicos da filial responsável. O CPF fica reservado ao cadastro. PDFs já registrados conservam a identificação que constava na emissão. Filiais sem configuração continuam emitindo pelos fluxos existentes.

A central em `/dedetizacao/laudos` reúne os contratos e certificados emitidos nas ordens, os laudos e termos gerados no Tonni e os arquivos recebidos vinculados a uma ordem. Use busca por protocolo, título, cliente ou ordem e os filtros de tipo, origem, situação e período. Na ordem, **Central de documentos da ordem** abre o recorte correspondente. Os contratos e certificados da ordem continuam usando a emissão e o PDF existentes.

Para gerar um laudo ou termo de vistoria, selecione a ordem, uma inspeção de manejo confirmada, o responsável e, quando necessário, um modelo publicado. A ação **Gerar laudo ou termo** na inspeção já preenche a origem. Confira a prévia e use **Registrar documento**. Se a inspeção for revisada depois do rascunho, revise e salve o documento antes do registro. O PDF registrado preserva o conteúdo, o modelo e a revisão usados.

Use **Registrar arquivo recebido** para guardar um PDF, PNG, JPEG ou WebP de até 3 MB. Um contrato recebido precisa de uma etapa de contrato concluída. No rascunho, cada substituição gera uma nova versão de arquivo e mantém as anteriores no histórico. Cadastro e edição usam a mesma página. Depois do registro, a ficha preserva responsável, data, autor, origem e arquivos. O administrador pode arquivar e restaurar documentos com o histórico disponível.

A consulta exige acesso operacional à ordem. Gravação e registro exigem permissão de relatórios. Contratos também exigem acesso financeiro. Os arquivos ficam em armazenamento privado, com a autorização verificada a cada download. A migração 20 acrescenta `dedetizacao_manejo_documento`, `dedetizacao_manejo_documento_arquivo` e a chave de escopo usada no vínculo com a inspeção.

## Contas a pagar, comissões e reembolsos em Dedetização

Em `/dedetizacao/financeiro`, consulte despesas por protocolo, favorecido ou descrição, com filtros de tipo, situação, vencimento, fornecedor e categoria. O filtro inclui os cadastros arquivados, para consultar os lançamentos históricos. A lista mostra uma linha por parcela. Os totais mostram valor ativo, pago e saldo das parcelas no recorte. O CSV e o Excel usam os mesmos filtros. **Nova despesa da ordem** preenche a origem e volta à ordem ao salvar ou cancelar. **Lançar comissão desta cobrança** vincula a conta a receber e volta à cobrança, que dá acesso às comissões vinculadas. Uma despesa avulsa abre a própria ficha depois do cadastro.

Cadastro e edição usam o mesmo formulário. Informe tipo, favorecido, descrição, emissão, primeiro vencimento e valor total. Para vincular um fornecedor, escolha o cadastro da filial. O nome já preenche o favorecido no registro. A categoria da despesa é opcional e fica separada da classificação da comissão. Em **Parcelar despesa**, é possível informar até 24 vencimentos e valores. A soma precisa coincidir com o total. Documento de referência e comprovante são opcionais. Os comprovantes aceitam PDF, PNG, JPEG ou WebP de até 3 MB. Outro comprovante acrescenta uma entrada ao histórico com autor e horário. A ficha verifica a permissão financeira da filial a cada download.

Em **Fornecedores** e **Categorias de despesas**, o administrador com Financeiro pode cadastrar, editar, arquivar e restaurar. O fornecedor usa nome ou razão social, CPF ou CNPJ, telefone e e-mail, com apenas o nome obrigatório. A categoria usa um nome. Cada ficha dá acesso às despesas vinculadas. A despesa conserva os nomes registrados no lançamento ao renomear ou arquivar a ficha.

Na API `/dedetizacao/api/v1/financeiro`, consulte o mesmo recorte com os parâmetros `ordem`, `cobranca`, `fornecedor` ou `categoria`. O campo `parts` do cadastro ou da edição recebe os objetos com `dueOn` e `amount`. Ao baixar uma despesa parcelada, informe o número em `/pagamentos?parcela=2`. Para enviar um comprovante no cadastro ou na edição, envie um formulário multipart com o JSON da despesa no campo `dados` e o arquivo no campo `comprovante`.

Registre pagamentos parciais ou totais na parcela selecionada. A comissão vinculada fica em **Aguardando recebimento** até a quitação da cobrança. O estorno preserva o pagamento original, exige motivo e reabre o saldo da parcela correspondente. Para cancelar uma despesa com valor pago, estorne os pagamentos primeiro. Cancelamento e restauração preservam o protocolo e o histórico. Depois da primeira baixa, a correção financeira passa pelo estorno. Somente administradores com permissão financeira podem gravar. O relatório de receitas e despesas consolida o título uma vez, com o total e o pago de todas as parcelas na competência de emissão.

A versão 28 cria `dedetizacao_manejo_despesa_parcela` e vincula cada baixa ou estorno a uma parcela. A migração preserva saldo, vencimento e histórico das despesas anteriores na parcela 1. Aplique a migração e as concessões da conta web de Dedetização antes de atualizar a instância.

### Fechamentos de comissões

Em `/dedetizacao/comissoes`, selecione a competência e consulte o acompanhamento anual, a apuração por pessoa e os fechamentos do mês. Na despesa do tipo **Comissão**, escolha a pessoa da equipe ou informe o nome do favorecido. Classifique o lançamento como **Execução**, **Diária** ou **Venda** e informe a competência quando for diferente do mês de emissão. Comissões anteriores vinculadas a uma cobrança entram como venda, as vinculadas apenas a uma ordem entram como execução e as demais aparecem sem classificação. O mesmo nome digitado agrupa os lançamentos manuais. Se houver homônimos, vincule cada lançamento à pessoa da equipe correspondente.

Em **Novo fechamento**, selecione competência e pessoa. A prévia separa os lançamentos liberados dos que aguardam quitação do cliente. A confirmação guarda cada despesa uma única vez no fechamento ativo. Se houver lançamentos posteriores ou mais de 100 elegíveis, faça um fechamento complementar. A carteira mostra a quantidade de ordens vinculadas, os valores por categoria e os estados de pagamento. **Exportar mês** usa o recorte da tela.

Na ficha, **Registrar baixa consolidada** registra o pagamento já realizado sobre os saldos das parcelas das despesas de origem. Se uma cobrança voltar a ficar pendente, confira as comissões aguardando pagamento antes de registrar a baixa consolidada. As baixas e os estornos por parcela continuam na ficha de cada despesa. O fechamento mostra os repasses e os valores estornados. Depois de estornar os pagamentos existentes, **Reabrir fechamento** libera os lançamentos e guarda o histórico do fechamento reaberto. A leitura e a exportação exigem Financeiro na filial. As operações de fechamento, baixa e reabertura exigem também o perfil Administrador.

## Relatórios de atendimento e custos em Dedetização

Abra `/dedetizacao/relatorios/atendimento` pelo menu, pelo relatório geral ou pelo atalho da ordem. Escolha a visão e filtre por cliente, origem, serviço, responsável e período. O atalho da ordem preenche a origem. Os totais usam todos os registros do recorte. A prévia mantém filtros e paginação e dá acesso a CSV e PDF. O relatório geral da filial e o consolidado da empresa continuam disponíveis.

- **Atendimentos** usa a data da agenda ou da realização das visitas e a data registrada nas inspeções. A taxa de retorno divide os retornos realizados pelas visitas realizadas. As inspeções incluem somente registros confirmados e revisados.
- **Comercial** mostra o funil, a origem e a situação dos orçamentos pela data do cadastro. O campo **Vendedor** filtra oportunidades e orçamentos, e o ranking soma os aprovados ou convertidos por vendedor. O responsável pelo cadastro permanece disponível pela auditoria. A visão exige administração operacional e os orçamentos exigem permissão financeira.
- **Receitas e despesas** filtra pela emissão dos títulos e dos lançamentos. Mostra valores, baixas e saldos atuais. O vendedor da negociação vem do orçamento convertido e acompanha a cobrança e as despesas da ordem. Cada cobrança entra uma vez e os registros cancelados ficam fora dos totais. As comissões mantêm a situação da cobrança vinculada.
- **Produtos e consumo** filtra as entradas e as baixas confirmadas pela data da movimentação. O agrupamento mantém a unidade de cada produto. Os custos financeiros vêm das despesas de produto cadastradas.

Informe cidade, UF e tipo no cadastro do endereço da filial. Selecione o endereço do cliente ao abrir uma oportunidade, um orçamento ou uma visita. O registro conserva a classificação e a localização da revisão selecionada. A inspeção usa o endereço do ponto de manejo. Atendimentos e Receitas e despesas permitem filtrar por cidade, UF, tipo de local, local atendido e situação. A cobrança recorrente usa o endereço da visita vinculada. Registros anteriores e locais informados em texto continuam disponíveis com os campos geográficos vazios.

Selecione o vendedor entre os integrantes ativos da filial ao cadastrar ou editar a oportunidade ou o orçamento em rascunho. Ao abrir um orçamento pela oportunidade, o formulário sugere o vendedor da negociação. É possível escolher outro ou salvar sem vendedor. Um vínculo desativado continua visível nos registros que já o usavam.

A permissão de relatórios permite consultar e exportar dados da filial. O técnico consulta visitas sob sua responsabilidade, registros de ordens atribuídas e inspeções avulsas que registrou. Os valores exigem a permissão financeira. Consulta e exportação geram auditoria. A API `/dedetizacao/api/v1/relatorios/atendimento` aplica os mesmos filtros e permissões da página.

## Relatório de clientes em Dedetização

Abra **Relatório de clientes** no menu de Dedetização. Use o período do primeiro vínculo com a filial ou selecione **Todos os períodos** para incluir fichas antigas sem data registrada. Filtre por nome, tipo de pessoa, cidade e UF. A identificação usa CPF para pessoa física e CNPJ para pessoa jurídica. As demais fichas aparecem em **Sem documento**.

Cada ficha conta uma vez nos totais de clientes e uma vez em cada combinação de cidade e UF dos seus endereços ativos. A lista exibe o contato da própria filial e abre a ficha do cliente. A prévia, o PDF e o CSV preservam o recorte. O relatório só está disponível com as permissões de clientes e relatórios.

## Origens comerciais e histórico de conversas em Dedetização

Ao cadastrar ou editar uma oportunidade, informe o telefone de contato quando disponível. Abra **Histórico de conversas** para registrar data, horário de Brasília, canal e resumo. Cadastro e edição usam o mesmo formulário. O histórico exibe quem registrou a conversa. Use **Arquivar** e **Restaurar** para corrigir a composição do histórico. Conversas já realizadas são registradas manualmente.

Abra **Origens comerciais** pelo menu ou pelo funil e filtre as oportunidades pela data de entrada, origem ou busca por nome, telefone, cidade e protocolo. O relatório mede a evolução semanal, a participação de cada origem e as oportunidades que geraram ordem. O primeiro e o último contato usam conversas ativas registradas naquela oportunidade. O primeiro agendamento usa a visita inicial vinculada à ordem.

Com permissão financeira, consulte a aprovação dos orçamentos, o valor aprovado, a média por aprovação e a receita faturada. A receita usa os títulos ativos vinculados às ordens das oportunidades selecionadas. O PDF inclui os totais e a análise por origem. O CSV contém as linhas detalhadas do mesmo recorte.

## Captação de orçamentos em Dedetização

Abra **Captação de orçamentos** pelo menu ou pelo funil de oportunidades. Um administrador com acesso a Operações e Clientes na filial informa o nome do formulário e, se desejar, uma apresentação. Cadastro e edição usam os mesmos campos. A ficha mostra o link público. Arquivar ou renovar desativa o endereço anterior. Restaurar gera um novo endereço e mantém as solicitações recebidas.

No formulário público, informe o nome, telefone com DDD ou e-mail, bairro e cidade ou outro local de atendimento, e descreva o serviço. Após o envio, a página mostra um protocolo curto para contato com a filial.

Em **Solicitações recebidas**, filtre por origem, formulário, situação, protocolo, nome, telefone ou local. Na ficha da solicitação, o administrador pode registrar uma recusa com motivo ou selecionar um cliente ativo da filial. Para cadastrar uma ficha nova, confirme a criação e informe o endereço principal e, se disponível, o CPF ou CNPJ. O cadastro preserva as fichas já existentes. Vendedor e data da próxima ação são opcionais.

Quando o número da filial está configurado para WhatsApp, a fila mostra um link com a mensagem **Quero um orçamento**. Pedidos em texto encaminhados pelo canal entram como pendentes. Na triagem, confira o nome, informe o local do atendimento e revise a demanda da oportunidade. A ficha conserva a mensagem recebida. Quando o provedor fornece apenas o identificador do usuário, a ficha o mostra no lugar do telefone.

Uma solicitação aproveitada abre uma oportunidade com origem **Formulário** ou **WhatsApp** e data do pedido. A ficha da oportunidade abre a solicitação de origem e permite iniciar o orçamento com o local e a demanda revisados. O relatório **Origens comerciais** inclui as oportunidades aproveitadas no período da solicitação.

## Custo de produtos e área tratada em Dedetização

Na ficha de um lote, selecione **Registrar compra**. Informe a data de recebimento, fornecedor, documento ou referência, quantidade e custo unitário. A prévia mostra o total e o saldo previsto. A confirmação atualiza o saldo e grava o custo na mesma operação. A ficha da compra permite estornar o lançamento quando o lote tem saldo suficiente. O movimento original fica no histórico e a compra estornada sai dos totais financeiros.

Ao concluir uma visita, registre a área medida em m² quando houver tratamento. O administrador da filial pode corrigir a área de uma visita concluída. O relatório **Custo de produtos** usa a data de recebimento das compras e a data de conclusão das visitas. A cobertura de medição aparece ao lado do total de visitas. A média por m² divide o valor comprado pela área medida. A média por visita usa o número de visitas concluídas.

Em **Referências por serviço**, informe o mínimo por visita e a referência por m². Cadastro e edição usam o mesmo formulário. O relatório compara cada referência ativa com a média geral da filial no período. O CSV lista as compras e os estornos. O PDF também inclui indicadores e o comparativo. Saldos iniciais, entradas sem custo e despesas manuais continuam consultáveis nas respectivas telas.

## Cadastro de água, gás e acessórios

Em **Água, gás e acessórios**, filtre os produtos da filial por situação, categoria ou saldo abaixo do mínimo. A busca aceita código, nome, categoria e embalagem. **Novo produto** e **Editar** abrem o mesmo formulário em página inteira.

Informe código, nome, categoria (**Água**, **GLP** ou **Acessório**), embalagem, saldo e preço base. Volume, capacidade e estoque mínimo são opcionais. O alerta aparece quando o saldo real fica abaixo do mínimo. A ficha mostra a situação e abre os movimentos, a tabela de preços, as compras e a venda de balcão de acordo com as permissões. O preço base é a referência padrão do balcão. Os pedidos de entrega aplicam as regras de preço e vigência do próprio fluxo.

Produtos anteriores à migração continuam disponíveis pelo mesmo código e preservam o histórico. Ao editar, preencha os novos campos na ficha existente. O cadastro e a edição usam as permissões de Operação e Financeiro da filial. A API `/agua-e-gas/api/v1/cadastros` aceita os campos `category`, `packaging`, `capacity` e `minimumStock` em `waterProduct` e expõe os filtros `categoria` e `abaixoDoMinimo` na listagem. Os clientes anteriores podem continuar usando o contrato original.

## Preços, taxas e pedidos em Água e Gás

Em `/agua-e-gas/precos`, filtre as tabelas por produto, bairro e situação. O cadastro e a edição usam a mesma página Razor. Defina produto da filial, área ou bairro, início da vigência, preço com troca, preço sem troca, venda avulsa e taxa de entrega. A prévia calcula o valor unitário, o subtotal, a taxa e o total para uma quantidade e modalidade. Arquivamento e restauração têm controle de revisão e auditoria. Cadastre outra tabela para alterar o produto, o bairro ou a data de início.

A lista e a ficha exigem permissão operacional e financeira. Alterações exigem também o perfil Administrador. A ficha do produto abre a lista de tabelas filtrada ou o formulário com o produto preenchido. A API `/agua-e-gas/api/v1/precos` usa as mesmas regras.

Em **Pedidos de venda**, a ordem usa o cliente da filial e o produto registrado na primeira etapa. Para produtos com tabela, selecione um endereço do cliente, canal, modalidade, forma de pagamento prevista e quantidade. **Calcular prévia** usa a última vigência ativa do produto para o bairro do endereço. O bairro é comparado sem diferenças de acentuação, espaços repetidos ou maiúsculas. Se a tarifa ou os dados da prévia mudarem antes do registro, o sistema solicita uma nova prévia. Uma vez registrada a etapa ou enviada para aprovação, a revisão, os preços e o endereço ficam no histórico da ordem. Produtos que ainda não têm tabela usam o preço-base preservado e a taxa informada na etapa.

O endereço confirmado preenche a rota. A entrega parcial calcula o valor pelas unidades entregues e pela taxa confirmada, volta o saldo não entregue ao estoque e mantém o valor disponível para recebimento e fechamento. O faturamento da filial inclui a ordem concluída. Balcão, link público de pedidos e caixa de rota têm itens próprios na matriz.

A migração 14 de Água e Gás acrescenta `agua_e_gas_preco_entrega`, com vínculo ao produto da mesma filial. A conta web exige leitura, inclusão e atualização nessa tabela.

## Movimentos de estoque, compras e fornecedores em Água e Gás

Em `/agua-e-gas/estoque`, consulte o saldo de cada produto e filtre o histórico por código, produto, tipo, período, pedido ou compra. A ficha mostra quantidade, variação, saldo anterior e posterior, data, responsável e origem. O pedido, a ficha do produto e a compra recebida abrem os movimentos correspondentes. O técnico consulta o estoque da própria filial e os movimentos de pedidos atribuídos a ele. Somente quem tem permissão financeira vê a referência da compra.

Na separação, o saldo disponível baixa pela quantidade do pedido. A entrega registra a quantidade entregue e conserva a baixa já feita. Na entrega parcial, um movimento de devolução repõe as unidades separadas que ficaram sem entrega. O estoque e o evento da ordem gravam na mesma transação, inclusive no reenvio da etapa. O ajuste avulso exige perfil Administrador e registra motivo e data. A prévia mostra o saldo resultante e a confirmação revalida a revisão do produto. Alterações de saldo pela ficha do produto usam as permissões operacional e financeira do cadastro e geram lançamento no mesmo histórico.

Em `/agua-e-gas/compras` e **Fornecedores**, cadastre e edite no mesmo formulário de página inteira. O fornecedor pertence à filial. Compras pendentes impedem seu arquivamento e podem ser canceladas com motivo. Uma compra guarda o fornecedor, o produto, a quantidade, o valor total opcional e a previsão de recebimento. A prévia confere o saldo. O recebimento confirmado lança a quantidade integral no estoque uma única vez e fixa a compra no histórico. A ficha preserva o nome do fornecedor registrado na compra. Essas rotinas exigem operação e permissão financeira. Cadastro, alterações, recebimento e cancelamento exigem perfil Administrador.

A migração 15 cria `agua_e_gas_fornecedor_entrega`, `agua_e_gas_compra_entrega` e `agua_e_gas_movimento_entrega`. Ela registra o saldo disponível de cada produto existente como movimento de abertura no dia da atualização. A conta web precisa de leitura, inclusão e atualização em fornecedores e compras e de leitura e inclusão no histórico. As APIs `/agua-e-gas/api/v1/compras` e `/agua-e-gas/api/v1/estoque` aplicam as mesmas regras das telas.

## Vasilhames, trocas e comodatos em Água e Gás

Cadastre os tipos em `/agua-e-gas/vasilhames/tipos` e vincule os produtos da filial que usam o mesmo vasilhame. A ordem guarda o tipo na etapa de seleção do produto. A modalidade de venda é obrigatória no pedido desse produto, inclusive quando a filial usa preço-base e taxa manual. Ao confirmar uma entrega com troca, o sistema registra os cascos recebidos e a diferença pendente sobre as unidades efetivamente entregues. A sincronização da etapa grava os movimentos na mesma transação da entrega e usa o identificador original em caso de reenvio.

Em `/agua-e-gas/vasilhames`, consulte os saldos de cascos pendentes e os saldos em comodato por cliente e tipo. O histórico filtra por cliente, tipo de vasilhame, movimento, pedido ou comodato. Um retorno pode partir do pedido ou da ficha de pendência. A prévia mostra o saldo anterior e o saldo esperado, e a confirmação revalida a disponibilidade e o vínculo com a origem. Use movimentos avulsos para registrar pendências conhecidas de operações anteriores ou produtos sem vínculo. O técnico consulta os movimentos dos pedidos que lhe foram atribuídos. A administração da filial cadastra tipos e registra movimentos avulsos.

Em `/agua-e-gas/comodato`, o cadastro e a edição do rascunho usam o mesmo formulário. Informe cliente, tipo, quantidade, entrega, previsão de retorno, responsável, valor de reposição opcional e condições. A prévia permite revisar a ficha. A entrega confirmada registra o empréstimo e disponibiliza o termo em PDF. O termo conserva os dados do empréstimo após devoluções. A ficha acompanha rascunhos, empréstimos em aberto, vencidos, devolvidos e cancelados. Cada devolução parcial ou total registra quantidade, condição, autor e data e reduz o saldo do próprio comodato. A carteira e o termo exigem perfil Administrador, permissão operacional e permissão financeira.

A migração 16 acrescenta as tabelas de tipos, vínculos com produtos, comodatos e movimentos. As APIs `/agua-e-gas/api/v1/vasilhames` e `/agua-e-gas/api/v1/comodato` aplicam as mesmas regras. Os movimentos gravados antes do vínculo manual de um produto exigem conferência a partir dos registros de origem.

## Contratos de fornecimento em Água e Gás

Em `/agua-e-gas/contratos`, consulte contratos da filial por cliente, código, produto e situação. `/agua-e-gas/contratos/novo` e `/agua-e-gas/contratos/{id}/editar` usam `WaterSupplyForm`. O formulário registra cliente, produto, vigência, quantidade por entrega, preço unitário, taxa, termos, período, valor pactuado e primeira data prevista de faturamento. Um comodato entregue pode ser vinculado se for do mesmo cliente e corresponder ao tipo de vasilhame do produto. Também é possível iniciar pela ficha do comodato.

A prévia permite conferir as condições antes de salvar. O rascunho aceita edição com controle de versão. A ativação fixa os dados do acordo e disponibiliza o contrato em PDF. A lista mostra a próxima data prevista, calculada sobre a primeira data e a periodicidade. O encerramento registra motivo e mantém o PDF e o histórico. A carteira, as alterações e o download exigem perfil Administrador com permissões operacional e financeira na filial.

Na ficha, **Iniciar pedido** abre o formulário de ordem com o cliente do contrato. O servidor valida o produto, a quantidade e a data da entrega dentro da vigência. O reenvio do mesmo pedido na data devolve o registro já criado. A prévia de venda aplica preço e taxa do contrato. Separação, rota, entrega, recebimento e fechamento usam as condições confirmadas, inclusive para pedidos abertos antes do encerramento. O faturamento por contrato gera a cobrança fixa por competência e oferece o atalho para preparar a NFS-e. [Faturamento por contrato](#faturamento-por-contrato-em-água-e-gás)

A migração 17 cria `agua_e_gas_contrato_fornecimento` e `agua_e_gas_contrato_fornecimento_ordem`. A conta web tem permissão de leitura, inclusão e atualização no contrato, e de leitura e inclusão nos vínculos com pedidos. `/agua-e-gas/api/v1/contratos` aplica as mesmas regras da interface.

## Envio de termos e contratos em Água e Gás

Após a entrega do comodato ou a ativação do contrato, escolha **Enviar termo** ou **Enviar contrato** na ficha. A tela usa a revisão publicada e mostra os contatos ativos do cliente na filial. Escolha e-mail ou WhatsApp, quando habilitado, e o destinatário do canal. A solicitação exige perfil Administrador e permissões de Operações, Financeiro e Clientes. O usuário acompanha no histórico a data da solicitação, a situação do envio, o destinatário mascarado e a validade. O PDF guardado na solicitação mantém o conteúdo enviado. Use **Revogar link** para cancelar um envio ainda na fila ou impedir novos acessos a um documento enviado.

O cliente recebe um link válido por sete dias e pode consultar e baixar o PDF em `/agua-e-gas/receber-documento`. Cada acesso revalida a validade, o vínculo, a filial e a revisão do contato. A auditoria registra consulta, envio, revogação e download. O aceite dos provedores externos ainda depende da homologação da filial. [Operação de Água e Gás](operacao.md#envio-de-termos-e-contratos-em-água-e-gás)

## Recebíveis e caixa em Água e Gás

Em **Recebíveis e venda a prazo → Configurar Pix**, um administrador com permissão financeira cadastra e ativa a chave da filial. A configuração usa o mesmo formulário para cadastro e edição. A chave fica protegida e pode ser substituída no formulário.

Em uma cobrança ou parcela em aberto, **Cobrar Pix** gera um QR Code estático e o código Pix Copia e Cola com o saldo atual. Repetir a geração para as mesmas versões da cobrança e da configuração recupera o código existente. Alterações no saldo, nos dados da cobrança ou na configuração retiram o código anterior da exibição ativa e preservam seu histórico.

Confira o crédito no banco e use **Registrar recebimento** para abrir a baixa com forma Pix e o identificador da transação na referência. O recebimento confirmado alimenta o extrato e o recibo. Em caso de mudança de valor, gere um código atualizado e combine o envio com o cliente. A aplicação usa o formato estático descrito pelo Banco Central. [Manual de Padrões para Iniciação do Pix](https://www.bcb.gov.br/content/estabilidadefinanceira/pix/Regulamento_Pix/II_ManualdePadroesparaIniciacaodoPix.pdf).

Depois da entrega, a etapa **Recebimento** confere o total faturado e oferece uma prévia da baixa inicial e do saldo. **A prazo** exige valor inicial zero e vencimento. Um recebimento parcial sem data informada usa o dia do lançamento como vencimento. Ao confirmar, a mesma transação grava a etapa, o título único do pedido e a baixa inicial quando houver pagamento. A ordem preserva o total faturado, e o caixa considera apenas os valores pagos ou estornados. A etapa de recebimento de pedidos encerrados antes da migração permite gerar o título pelo histórico, com prévia disponível na carteira para baixas posteriores.

Em `/agua-e-gas/contas-a-receber`, filtre cobranças por referência, cliente, vencimento e situação. Cadastro e edição da cobrança avulsa usam `WorkshopReceivableForm`. As fichas têm parcelas, prévia de baixa, recebimentos parciais, recibo em PDF, estorno e saldo do cliente. A exportação CSV usa os filtros da lista. Uma cobrança com origem no pedido conserva os dados faturados. As consultas, gravações e baixas seguem a empresa, a filial e a permissão financeira. A etapa da ordem também exige permissão operacional.

Em `/agua-e-gas/contas-a-pagar`, o formulário compartilhado atende contas avulsas e contas iniciadas pela ficha de uma compra recebida. No vínculo com a compra, o fornecedor e o total vêm da ficha de origem e a emissão deve ser igual ou posterior ao recebimento. Uma compra gera no máximo uma conta. As baixas por parcela e os estornos aparecem no caixa.

Em `/agua-e-gas/financeiro` ou `/agua-e-gas/caixa`, consulte o saldo e os movimentos por período. `WorkshopCashForm` é a página compartilhada para prévia, cadastro e edição de entradas e despesas avulsas. `/agua-e-gas/fechamentos` guarda as versões do fechamento mensal e permite reabertura com motivo. Datas fechadas ficam protegidas contra novos movimentos e alterações. O relatório de fechamento de uma ordem continua na ficha da etapa. A conciliação consolidada por rota, as cobranças automáticas por Pix e emissão fiscal seguem pendentes.

A migração 18 cria as oito tabelas de títulos, parcelas, baixas, lançamentos e fechamento de caixa de Água e Gás. Os pedidos anteriores são preservados e podem ser vinculados à carteira pelo histórico da etapa. As APIs de `/contas-a-receber`, `/contas-a-pagar`, `/caixa` e `/fechamentos` sob `/agua-e-gas/api/v1` compartilham a mesma validação das telas.

## Vendas de balcão em Água e Gás

Em `/agua-e-gas/balcao`, consulte vendas por código, cliente, produto, período e situação. **Nova venda** abre `/agua-e-gas/balcao/novo` em página inteira. O atalho da ficha do produto usa o mesmo formulário com o produto em uso. Informe produto, quantidade, preço unitário opcional e forma de pagamento. Com preço em branco, o sistema usa o cadastro do produto. Dinheiro, Pix e cartão aceitam consumidor sem cadastro. **A prazo** exige cliente ativo da filial e vencimento.

A prévia apresenta preço, total e saldo de estoque antes e depois. A confirmação revalida o saldo e a revisão do produto. Um reenvio com os mesmos dados devolve a ficha já registrada. A venda baixa o estoque na mesma transação e disponibiliza o comprovante em PDF. Uma venda à vista aparece no caixa. Uma venda a prazo gera um título com vínculo à venda e entra no caixa conforme as baixas. O relatório geral da filial usa o valor faturado da venda e deduz cancelamentos na data em que foram registrados.

O Administrador confirma o cancelamento depois de conferir a devolução. A operação restaura a quantidade do produto e registra motivo, autor e data. Uma venda à vista gera um estorno no caixa. Para cancelar uma venda a prazo com pagamentos registrados, estorne as baixas na ficha do recebível. A venda e os movimentos anteriores ficam disponíveis para consulta. A operação exige permissões financeira e operacional. O Técnico consulta suas próprias vendas.

A migração 19 cria `agua_e_gas_balcao_venda` e a chave de escopo para os vínculos com movimentos de estoque. A API `/agua-e-gas/api/v1/balcao` usa as mesmas regras das telas.

## Custo e margem da rota em Água e Gás

Em `/agua-e-gas/simulador`, informe quilometragem, paradas, preço do diesel e consumo do veículo. Informe a receita ou calcule-a pela quantidade e pelo preço de venda. O custo de compra por unidade e os outros custos entram nos dois cenários. Se o preço alternativo do diesel estiver em branco, o comparativo acrescenta R$ 1,00 por litro. A tela mostra combustível, custo total, custo por parada, resultado e margem. **Restaurar valores de exemplo** recupera a simulação do protótipo.

**Roteirização de entregas** leva a quantidade de paradas e a distância quando ela estiver disponível. Nas etapas **Rota** e **Fechamento**, a ficha abre o simulador com a quantidade e o total do pedido confirmado. Depois da entrega, usa a quantidade realmente entregue e o valor registrado, inclusive em entrega parcial. A tela identifica a origem e permite ajustar os valores da simulação. A quilometragem é preenchida pelo usuário quando não vem da roteirização.

Depois de calcular, use **Baixar resumo em PDF** ou **Compartilhar resumo**. O segundo botão prepara o mesmo arquivo. Use **Escolher aplicativo** quando o dispositivo aceitar o compartilhamento de arquivos. **Baixar PDF para anexar** guarda o PDF para envio manual. Ao mudar um campo, calcule novamente para compartilhar. Se o pedido de origem mudar, reabra a simulação para usar a nova versão.

A página e a API `/agua-e-gas/api/v1/simulador` exigem permissão operacional e financeira na filial e conferem o acesso à ordem. A auditoria registra a consulta ao pedido e a geração do PDF.

## Link público de pedido em Água e Gás

Em `/agua-e-gas/link-pedido`, o administrador da filial pesquisa links por código, referência ou local de publicação. Cadastro e edição usam o mesmo formulário em página inteira. Informe a referência pública, escolha os produtos publicados e vincule um cliente quando o link for exclusivo. A ficha mostra o endereço, o QR para impressão, os acessos e as opções de copiar, compartilhar ou abrir um rascunho de e-mail. Arquivar suspende o acesso público e mantém as solicitações recebidas no histórico.

Em `/agua-e-gas/pedir/{chave}`, o cliente escolhe produto, quantidade e modalidade de troca, informa o endereço, o telefone e o pagamento previsto. A prévia usa a tabela vigente para aquele produto e bairro, com preço unitário, subtotal, taxa e total. A confirmação revalida a prévia e o saldo e registra um protocolo único. A filial combina o pagamento no atendimento.

Na fila **Solicitações recebidas**, filtre por link de origem, situação, protocolo, recebedor ou produto. Para aceitar, confirme o cliente e a previsão da entrega. É possível cadastrar o cliente pelo próprio fluxo e voltar à solicitação com ele selecionado. A recusa exige motivo. A ordem aceita usa o endereço, produto, quantidade, modalidade, meio de pagamento previsto, taxa e preço da solicitação. A separação e a entrega continuam pelo roteiro da filial. A entrega parcial calcula o valor conforme a quantidade efetiva e preserva a taxa acordada.

O painel e a API `/agua-e-gas/api/v1/link-pedido` exigem perfil Administrador com permissões de operação, finanças e clientes. A consulta e as decisões registram auditoria. A migração 20 cria as tabelas de links, produtos publicados e solicitações.

## Separação, despacho e rotas em Água e Gás

Em `/agua-e-gas/separacao`, filtre pedidos por **A separar**, **Separado**, **Despachado** ou **Aguardando nova tentativa**, código e cliente. A ação **Conferir separação** abre a ordem com o produto e a quantidade confirmados. A prévia mostra o saldo atual e o saldo após separar. A confirmação revalida a disponibilidade e registra a baixa vinculada à etapa e ao responsável. O pedido separado fica disponível para programar uma rota.

Em `/agua-e-gas/rotas`, filtre por data, situação, código, veículo ou entregador. **Montar rota** e **Editar** usam o mesmo formulário em página inteira. Escolha o entregador da filial, acrescente até 30 pedidos separados e indique a sequência, a janela de cada parada e a quilometragem disponível. A ficha mostra as paradas no mapa esquemático e na lista com endereço. Uma programação cancelada guarda o histórico e libera os pedidos para outra rota.

Em **Prévia de despacho**, confira a sequência e o entregador. O despacho revalida as versões e atribui as ordens em uma transação. O entregador consulta a rota, confirma a parada com o endereço e a sequência registrados e segue para a entrega. Se o pedido não for entregue, use **Registrar não entrega** na ficha da rota e informe o motivo. A ficha registra data, hora e responsável. O administrador conclui a rota depois de registrar o resultado de todas as paradas. A ficha também encaminha a distância e o número de paradas ao simulador.

Em **Aguardando nova tentativa**, ou na parada sem entrega da rota original, abra **Programar nova tentativa**. O mesmo formulário de rotas abre com o código do pedido. A separação já registrada é reaproveitada. O despacho da nova rota habilita a confirmação da entrega. A rota anterior preserva a tentativa e apenas a rota da entrega efetiva entra na conciliação daquele pedido.

As APIs correspondentes ficam em `/agua-e-gas/api/v1/separacao` e `/agua-e-gas/api/v1/rotas`. A programação e o despacho exigem perfil Administrador com permissão operacional na filial. O técnico consulta as rotas despachadas em seu nome. A sugestão de sequência aproveita a geocodificação configurada no servidor. A sequência manual foi validada em MySQL de teste. A homologação com o provedor requer a chave e endereços do piloto.

## Faturamento por contrato em Água e Gás

Na ficha de um contrato publicado em `/agua-e-gas/contratos/{id}`, a seção **Faturamento por período** controla a cobrança fixa prevista em separado das entregas. Selecione uma data do calendário semanal, quinzenal ou mensal e escolha **Manual** ou **Automático**. A automação passa a emitir a partir da competência escolhida, inclusive quando ela já venceu. Passe ao modo manual para pausar a fila. Depois da primeira emissão, a competência inicial fica preservada.

Cada emissão cria um título a prazo em **Contas a receber**, com a data real de emissão, o valor pactuado e o vencimento da competência. O histórico mostra origem manual ou automática, valor e saldo e abre a ficha do título. O vencimento e o valor contratuais ficam vinculados à origem. O relatório soma cada emissão à filial e o caixa registra os valores baixados. Encerrar o contrato interrompe novas emissões e preserva os títulos anteriores. Pedidos de entrega continuam a usar a quantidade, o preço e a taxa do contrato.

O faturamento requer administrador com Operação e Financeiro na filial. A fila revalida o acesso do responsável na execução. `GET` e `POST /agua-e-gas/api/v1/contratos/{id}/cobrancas` consultam o histórico e emitem a primeira competência pendente. `POST /agua-e-gas/api/v1/contratos/{id}/cobrancas/configuracao` ajusta o modo e a competência inicial. O reenvio da competência existente retorna o mesmo título.

## Documentos fiscais em Água e Gás

Em `/agua-e-gas/fiscal`, o administrador com Operação e Financeiro consulta documentos por código, cliente, origem, ambiente ou situação. **Novo documento** e **Editar documento** usam o mesmo formulário em página inteira. O atalho **Preparar documento fiscal** também aparece nas fichas de pedidos entregues, vendas de balcão confirmadas e cobranças periódicas de contratos.

O formulário prepara a prévia de NF-e de produto a partir do pedido entregue ou da venda de balcão. Para NFS-e, a origem disponível é uma cobrança periódica de contrato. Revise a natureza fiscal com o emissor do piloto. Na entrega parcial, a quantidade, o preço e a taxa vêm das etapas registradas na ordem. Na venda de balcão, a prévia usa a venda confirmada. Na cobrança contratual, a prévia preserva a competência e o valor do recebível.

Escolha o ambiente pretendido, gere a prévia e salve o rascunho. Cada origem admite um documento por ambiente. A ficha mantém a prévia salva, o PDF com a marca **Sem valor fiscal** e o acesso à operação de origem. O rascunho pode ser arquivado e restaurado com auditoria. Em **Homologação**, a simulação local compara a prévia com a operação atual e registra o resultado, a data e o responsável. A ficha preserva a prévia de cada tentativa. A opção **Produção** registra a intenção no rascunho.

Em NFS-e, a ficha usa o cadastro fiscal da filial e os campos de código nacional e discriminação do serviço. Depois de gerar e salvar essa prévia, carregue a DPS assinada para produção restrita. A carteira mostra o estado do envio e permite consultar pela DPS e baixar o XML autorizado.

Em NF-e de produto, use a ficha de **Homologação** e anexe o XML assinado no painel da SEFAZ de Minas Gerais. Na entrega, o Tonni confere a quantidade entregue e o frete registrado. Na venda de balcão, confere o produto e o valor da venda confirmada. O painel mostra chave, tentativas, consulta e protocolo quando autorizado.

**Enviar ao contador** abre o formulário na carteira e na ficha. Pela carteira, selecione o período de cadastro e o ambiente. Pela ficha, o documento e o ambiente vêm preenchidos. Informe o e-mail do contador e escolha **Prévia em PDF** ou **XML autorizado**. A prévia mostra destinatário, documentos e valores. Depois de confirmar, acompanhe o status nos envios recentes da filial. O e-mail leva um ZIP de até 5 MB com até 20 documentos. As prévias em PDF têm a marca **Sem valor fiscal**. O XML só é incluído quando a carteira tem o retorno autorizado correspondente.

`/agua-e-gas/api/v1/fiscal` usa as mesmas regras da página para consultas, prévias, gravação, simulação e PDF. O serviço revalida a filial, versão, origem e valores antes de gravar. A simulação, a consulta e o PDF registram auditoria.

## Conciliação financeira das rotas em Água e Gás

Em `/agua-e-gas/rotas/{id}/fechamento`, a conciliação reúne os pedidos da rota concluída. O atalho está na rota e na etapa de fechamento da ordem. A tela separa o valor entregue, o valor dos recebíveis, os recebimentos líquidos e o saldo a prazo. O detalhamento usa as baixas e os estornos do pedido até a data de conferência. A categoria **Outros meios** agrega as demais formas de pagamento e a lista de movimentos identifica o meio de cada baixa.

Informe os valores conferidos de dinheiro, Pix, cartão, outros meios e a prazo. A prévia calcula a diferença entre o valor conferido e o valor registrado no sistema. A confirmação exige que todos os pedidos tenham recebimentos registrados ou títulos a prazo que correspondam ao valor entregue. Informe o motivo quando houver divergência na conferência. Se os movimentos mudarem após a prévia, gere outra antes de confirmar.

A confirmação registra uma revisão da conciliação. Para conferir movimentos posteriores, reabra a revisão com motivo e faça nova prévia. O histórico conserva os dados e os arquivos PDF e CSV de cada revisão. Os recebimentos e os estornos continuam sendo lançados na carteira da filial.

A consulta e os arquivos exigem permissões operacional e financeira na filial. Técnicos acessam as rotas atribuídas. A confirmação e a reabertura exigem perfil Administrador. A API correspondente fica em `/agua-e-gas/api/v1/rotas/{id}/fechamento`. Consultas, registros, exportações e reaberturas ficam na auditoria.

## Funil, unidades consumidoras e consumo em Energia Solar

Abra **Unidades consumidoras** pelo menu ou pela ficha de um cliente da filial. Informe identificador, distribuidora, instalação, cidade e classe. A lista também mostra os registros anteriores em **Aguardando vínculo**. Use **Vincular cliente e instalação** para completar o cadastro sem trocar o identificador. Cadastros e edição usam a mesma página. A conta de referência aceita PDF ou imagem até 3 MB e exige Operações e Financeiro. O arquivo passa pela verificação configurada no servidor.

Na unidade, abra **Cenários de consumo**. Informe consumo médio, tarifa, período de referência, data da tarifa e meta de compensação. **Prévia de premissas** calcula consumo a compensar e custo mensal estimado a partir dos dados informados. Salve e use **Conferir premissas** para liberar o cenário na oportunidade. Uma edição volta a exigir conferência. Uma revisão já vinculada continua disponível na operação com os dados registrados na época.

No **CRM e funil de vendas**, filtre por etapa, origem, responsável e data da próxima atividade. A unidade consumidora define o cliente da oportunidade. Informe contato local, responsável e próxima atividade. O administrador acompanha as oportunidades da filial. O técnico acompanha as que estão sob sua responsabilidade. Valores estimados seguem a permissão financeira.

Use **Criar operação fotovoltaica** para vincular uma operação à oportunidade. O prazo pode ser informado no formulário e o padrão é de 14 dias se o campo ficar vazio. Você pode selecionar as premissas ao criar a operação ou vinculá-las antes de registrar o consumo. A operação e a oportunidade oferecem atalhos entre as fichas conforme a autorização. A etapa de proposta leva ao estado **Em proposta**, a negociação pode ser registrada no funil e o aceite registrado na operação marca a oportunidade como **Ganha**. A perda exige motivo. Reabrir recupera a situação anterior e libera as próximas etapas.

## Conexão Meta e resultados de anúncios em Energia Solar

Em **Comercial → Conexão Meta**, o administrador com Operações informa o código de acesso, escolhe **Verificar código de acesso** e marca as contas de anúncios usadas pela filial. Também pode informar até dez identificadores separados por vírgula ou por linha e escolher uma página do Facebook. Se necessário, informe o identificador da página. **Conectar** salva os ativos confirmados. A ficha mostra a data da última verificação e oferece opções para trocar o código, ajustar os ativos e desconectar.

Em **Comercial → Resultados de anúncios**, selecione o período para consultar impressões e cliques por conta vinculada. A tela exige Operações e Relatórios. O valor gasto e a moeda original aparecem quando a conta do Tonni tem Financeiro.

Em **Comercial → Publicações do Facebook**, consulte a data, o texto e o endereço das publicações da página vinculada. Use **Próxima página** para consultar as publicações seguintes.

Em **Comercial → Contatos de anúncios**, o administrador com Operações e Clientes escolhe **Consultar formulários da Meta**, seleciona o formulário e confere nome, e-mail e telefone. Marque até 20 contatos e escolha **Importar selecionados**. Um contato já importado aparece com seu código, como **LM001**. A caixa tem busca por nome, formulário ou código e mostra contatos em triagem, encaminhados ou arquivados.

Na ficha, use **Encaminhar ao CRM** para abrir o formulário padrão de oportunidade com nome e contato preenchidos. Selecione uma unidade consumidora do cliente e o responsável. Ao salvar, a ficha passa a abrir a oportunidade vinculada. Na oportunidade, o fluxo usual permite abrir a operação fotovoltaica. Contatos que ainda aguardam triagem podem ser arquivados e restaurados.

## Rastreamento de propostas em Energia Solar

Em **Comercial → Rastreamento de propostas**, o administrador com Operações configura os identificadores do Google Analytics 4, do Google Tag Manager e do Pixel da Meta para a filial. Os campos ficam agrupados em **Cabeçalho**, **Início da página** e **Rodapé**. A opção do Google Tag Manager sem JavaScript depende de um contêiner preenchido.

Ao abrir um link vigente, o visitante pode permitir a medição, continuar com **Agora não** ou desativar a medição na consulta em andamento. O PDF está disponível em qualquer uma dessas escolhas. A tela de configuração mostra as visualizações e solicitações de PDF registradas pelo Tonni nos últimos 30 dias.

## Exportação de dados da empresa em Energia Solar

Em **Administração → Seus dados e sua conta → Exportar meus dados**, use **Solicitar exportação**. Em **Minhas exportações**, atualize a lista para acompanhar o protocolo e baixe o ZIP quando estiver disponível. A cópia fica disponível por sete dias após a geração.

O ZIP reúne planilhas de clientes, contatos, endereços, usuários, oportunidades, ordens, projetos, agenda, produtos, marcas, propostas e itens, além dos arquivos de documentos, comprovantes e assinaturas. A planilha **Arquivos** relaciona os arquivos aos registros de origem. O pacote inclui também as planilhas **Faturas da assinatura** e **Cupons da assinatura**. As propostas têm uma cópia de cada revisão e os PDFs emitidos são preservados no histórico de documentos.

A solicitação e o download exigem perfil Administrador na matriz e nas filiais, inclusive as arquivadas, com Clientes, Operação, Relatórios e Financeiro. Só o solicitante vê o pacote no seu histórico. Se a empresa adicionar uma filial ou o solicitante perder uma permissão exigida, o download é interrompido. O limite é de 64 MB compactados e 25 mil registros por planilha.

## Encerramento e reativação da empresa em Energia Solar

O administrador da matriz abre **Administração → Seus dados e sua conta → Encerrar conta**. A confirmação identifica a empresa e exige digitar **ENCERRAR**. A empresa sai do seletor de unidades ativas. Clientes, ordens, links públicos, chamados e pedidos da fila ficam indisponíveis durante a suspensão.

Um administrador com vínculo ativo na matriz ou em uma filial vê **Empresas suspensas** em **Empresa e filial**, com a data limite e o botão **Reativar empresa**. A reativação devolve acesso às unidades que já estavam ativas. As filiais arquivadas conservam sua situação, e operações ainda válidas voltam à fila. Após 30 dias, a empresa aguarda a exclusão definitiva dos seus registros e anexos em Energia Solar. Ao concluir, o Tonni remove a empresa do seletor e conserva o acesso pessoal dos usuários às suas outras empresas autorizadas. O encerramento cancela as faturas em aberto e encerra a vigência da assinatura e dos cupons. Depois da reativação, a empresa volta ao plano Gratuito com o histórico disponível.

## Assinatura e faturas em Energia Solar

**Assinatura** fica no menu e em **Administração**, para o administrador da matriz com Financeiro. A página mostra o plano atual, a vigência, as ofertas publicadas e a comparação dos recursos anunciados. Selecione **Conferir** no plano para revisar o valor, o início estimado e o vencimento antes de emitir a fatura. A confirmação ativa a vigência. A página da fatura mostra a situação e, quando configurado, o código Pix. Quando a conciliação automática está habilitada, o detalhe mostra a origem e o horário do recebimento. Se a cobrança ficar em **Pagamento em conferência**, acompanhe a situação na própria fatura ou procure o Suporte Técnico.

Em **Módulos da empresa**, confira como o Radar comercial e a Comparação de cenários estão disponíveis. Digite o código em **Tem um cupom?** e use **Aplicar cupom**. Os módulos liberados ficam disponíveis nas filiais para os usuários autorizados, mantendo o mesmo plano. O histórico mostra campanha, módulos, situação e data. O acesso das empresas cadastradas antes da migração fica identificado como **Acesso preservado**.

Se houver plano pago vigente, a prévia de um plano de maior valor pode oferecer **Trocar neste ciclo**. Confira as mensalidades, os dias restantes, a diferença e a data de pagamento. **Emitir fatura da diferença** mantém o plano atual em vigor até a confirmação. O novo plano usa o restante do mesmo ciclo. **Emitir fatura do próximo ciclo** cobra a nova mensalidade e agenda a vigência depois dos períodos já pagos.

Use **Faturas** para rever cobranças e períodos. A fatura proporcional mostra a memória do cálculo e abre o comprovante do plano anterior. Uma fatura em aberto pode ser cancelada. O cancelamento de assinatura mantém o período pago até o fim da vigência. Se a empresa for encerrada em **Seus dados e sua conta**, as faturas em aberto são canceladas e a vigência é encerrada imediatamente. A reativação volta ao plano Gratuito e preserva o histórico.

## Usuários da equipe em Energia Solar

Em **Equipe e convites**, selecione **Cadastrar usuário**. A ficha usa o mesmo formulário para cadastro e edição. Em **Perfil**, informe o nome e, se necessário, cargo, data de nascimento, CPF, telefone, celular ou WhatsApp, descrição e foto PNG ou JPEG de até 1 MB. Ao marcar **Engenheiro**, preencha o número e a UF do CREA. Em **Endereço**, preencha os campos aplicáveis. Em **Acesso**, informe o e-mail, selecione unidades, perfil e permissões e decida se o acesso deve ficar ativo após a aceitação do convite.

Após a aceitação, a ficha aparece em **Vínculos**. Abra a linha da unidade desejada para editar. A linha da própria conta permite consultar a ficha. O CPF aparece pelos quatro últimos dígitos. Para trocar, informe outro CPF. Para apagar, marque a remoção. Deixe o campo em branco para conservar o CPF registrado. As alterações de ficha, foto e acesso valem para a unidade que aparece no cabeçalho do formulário.

O cargo aparece nas propostas em que a pessoa é selecionada como responsável comercial. Ao indicar um engenheiro com CREA como responsável pelo projeto, a conta dele pode assinar as procurações desse projeto pela documentação técnica.

## Radar e relatórios comerciais de Energia Solar

Abra o radar pelo menu Comercial, pelo funil ou pelos Relatórios. Filtre por etapa, origem, responsável e período de cadastro. As etapas refletem a situação atual da oportunidade. **Propostas registradas** conta as oportunidades que já tiveram proposta registrada, mesmo quando houve mais de uma revisão. Abra o código da oportunidade para consultar sua ficha.

Com a permissão Financeiro, o valor em negociação usa a última proposta registrada disponível para o usuário. Quando houver apenas estimativa do funil, a tabela identifica a origem do valor. Em **Prévia de exportação**, confira as contagens e use **Exportar CSV** ou **Exportar PDF** para baixar todo o recorte.

## Painel comercial de Energia Solar

Na **Visão geral**, selecione o mês no **Painel comercial**. **Meus** considera as oportunidades sob sua responsabilidade. **Equipe** reúne as oportunidades da filial e fica disponível ao administrador. Os atalhos de acesso rápido abrem os formulários de proposta, produto ou cliente conforme as permissões.

**Propostas registradas** conta a primeira entrada de cada operação no fluxo de proposta, sem somar reapresentações. **Novos clientes no funil** conta a primeira oportunidade de cada cliente no recorte autorizado. A **Taxa de conversão** considera as propostas registradas no mês que tiveram aceite confirmado até o último dia exibido. Os indicadores mostram o período anterior. Para o mês em andamento, a comparação usa o mesmo número de dias quando disponível.

O **Pipeline comercial** mostra as propostas atualmente em negociação, aguardando resposta ou próximas do vencimento. O painel reúne propostas e aceites por dia, o funil por etapa e origem, a situação atual das revisões publicadas naquele mês e o histórico recente da oportunidade. O ranking agrupa por responsável da oportunidade. Receita aprovada, valor em negociação e ticket médio exigem Financeiro.

## Campanhas e modelos comerciais de Energia Solar

No menu **Comercial**, abra **Campanhas e modelos comerciais**. A lista aceita busca por código, nome ou canal, além de tipo e situação. Administradores podem cadastrar uma campanha, um modelo de proposta ou uma página comercial com nome, canal, conteúdo e data de revisão. **Conferir prévia** permite revisar o rascunho antes de salvar. A página comercial tem prévia interna e a lista traz um exemplo de campanha.

**Publicar revisão** disponibiliza o material na filial. Use **Nova revisão** a partir da última publicação para modificar o conteúdo. O histórico preserva o código do material e cada revisão. O arquivamento retira a revisão do uso atual. A restauração respeita a publicação mais recente e o limite de um rascunho ativo.

A campanha publicada pode preencher a origem de uma nova oportunidade. A ficha exibe a revisão usada e o material abre o funil filtrado por essa revisão. Com a permissão Financeiro, use um modelo publicado no formulário de proposta. O texto pode incluir variáveis como `{{cliente}}` e `{{protocolo}}`. A proposta conserva a revisão usada na prévia e na emissão do PDF.

## Catálogo, fontes e dimensionamento em Energia Solar

No **Módulos, inversores e serviços**, cadastre o item da filial. Módulos exigem potência e área unitária. Inversores exigem potência. Estruturas e serviços têm nome, identificação e fornecedor. Usuários com Financeiro podem consultar o preço de referência. O administrador pode editar, arquivar e restaurar os itens.

Em **Fontes de geração e irradiação**, informe coordenadas, inclinação, azimute a partir do norte e perdas. **Consultar prévia da fonte** recupera do PVGIS a geração líquida anual por kWp, a irradiação no plano e a referência histórica. Para entrada técnica manual, informe a origem, a data, a justificativa, a irradiação e a geração líquida com as perdas já consideradas.

Em **Dimensionamento fotovoltaico**, escolha uma operação com consumo conferido, um módulo ativo e a fonte de geração. Informe a área útil. A quantidade pode ser calculada pela meta de compensação ou informada no formulário dentro dos limites de área e potência. A prévia mostra o número de módulos, a potência, a geração e a cobertura estimadas. Salve, revise, confira e selecione para a operação. Os campos da etapa usam a revisão selecionada. A ficha da proposta tem acesso ao cenário registrado.

Após registrar a etapa **Dimensionamento**, abra **Desenho e arranjo do sistema**. O formulário reaproveita a unidade, a quantidade de módulos, a orientação e a inclinação. Escolha um modelo de inversor, a quantidade, as fileiras e a área aproveitável. Registre a premissa de sombreamento e anexe a planta em PDF ou imagem de até 3 MB. A prévia apresenta a distribuição visual, área ocupada, potência e relação CC/CA.

O administrador aprova e vincula o arranjo à operação. A proposta, o PDF emitido, o projeto e a instalação identificam a revisão vinculada. Enquanto a proposta ainda estiver em preparação, o administrador pode selecionar outra revisão aprovada da mesma operação. A ficha conserva a planta e o PDF do arranjo para usuários autorizados na filial.

Em **Comparação de cenários**, escolha uma operação e de dois a quatro dimensionamentos conferidos. Informe o horizonte, investimento e custo recorrente por alternativa. A tarifa da premissa é usada quando o campo **Tarifa simulada** fica vazio. A prévia exibe potência, geração, energia compensada, economia, saldo e o ano em que a economia acumulada cobre o investimento. A projeção limita a compensação à energia consumida. Premissas, cenários e resultados são preservados na revisão.

Salve e use **Conferir comparativo** para habilitar o vínculo. Se a etapa de dimensionamento continua em aberto, selecione uma das alternativas conferidas. Depois do registro, vincule apenas a alternativa usada na operação. O investimento aparece como referência na proposta com itens. Na etapa de proposta simplificada, o investimento é sugerido como valor inicial. O PDF identifica o comparativo, a revisão e o cenário escolhido. Consulte o PDF completo pelo detalhe do comparativo.

## Propostas fotovoltaicas e revisões

Em **Padrões de propostas**, o administrador com Operações e Financeiro configura a validade inicial de 1 a 365 dias, a situação após vencer, o modelo publicado, as observações e os termos da filial. A primeira revisão recebe esses valores. Ao abrir uma revisão da proposta anterior, a tela reaproveita os textos e a validade ainda vigente. Ajuste os campos antes de salvar. A escolha **Sem modelo** é aplicada à própria revisão. A opção **Marcar como expirada** sinaliza a revisão publicada cuja validade acabou. O aceite deve ter ocorrido dentro da validade registrada.

A tarifa configura o campo inicial de **Consumo, tarifa e premissas**. As perdas alimentam a nova fonte. Na entrada manual, a irradiação anual inicial é calculada a partir das horas de sol médias no plano multiplicadas por 365. Confira a referência e informe a geração líquida antes de salvar. O dimensionamento sugere o módulo pela potência quando a filial tem uma única opção ativa dessa potência. Os módulos, fontes e premissas já registrados mantêm as versões aplicadas.

Em **Propostas e versões**, escolha a operação com dimensionamento registrado e arranjo aprovado. O formulário carrega o cliente e as quantidades do módulo e do inversor preservados no arranjo. Adicione estruturas e serviços do catálogo. Informe custos unitários, validade, condições de pagamento e, quando disponível, um modelo publicado da empresa. O preço do catálogo é usado quando o custo da linha fica vazio. A margem é calculada sobre o preço final. O investimento total é a soma dos valores arredondados por linha.

Use **Calcular prévia** para conferir a composição. Salve o rascunho, abra **Prévia de envio** para ver a apresentação ao cliente e baixe o PDF, que exibe valores de venda. Use **Publicar revisão** e registre-a na operação. O registro respeita as aprovações configuradas e libera o aceite.

Em **Responsável comercial**, confirme a pessoa sugerida pela oportunidade, selecione outro integrante autorizado na filial ou escolha **Sem responsável comercial**. A prévia e o PDF mostram nome e cargo. Para inserir esses dados em um texto próprio, use `{{vendedor.nome}}` e `{{vendedor.cargo}}` em um modelo de proposta de Energia Solar. Os campos da ficha pessoal ficam fora da proposta.

Enquanto o aceite estiver pendente de registro, **Nova revisão** reaproveita a composição da última publicação. O nome e o cargo são gravados junto com a revisão, de modo que documentos já publicados conservam os valores da época. A comparação mostra os valores, os itens e as condições antes e depois. A publicação reapresenta a proposta quando as etapas de proposta e aceite são consecutivas. O histórico conserva os PDFs emitidos e o aceite registra o vínculo com a revisão vigente na operação.

### Compartilhar uma proposta

Em **Padrões de propostas**, ajuste a **Expiração do link público** de 1 a 365 dias. O prazo inicial é de sete dias. O último dia de acesso respeita também a data de validade da proposta, no horário de Brasília. Atualizar o padrão se aplica aos próximos links.

Depois de publicar, registrar a revisão na operação e emitir o PDF, abra **Compartilhar proposta** na ficha. O administrador da filial com Operações e Financeiro pode gerar e copiar o endereço. **Gerar novo link** substitui o anterior. **Revogar link** encerra o acesso. Uma revisão substituída perde o acesso público e o PDF continua disponível no histórico autorizado.

O cliente abre **Consultar proposta** sem entrar no Tonni. A tela indica a revisão e a validade do link e entrega o PDF emitido. O aceite permanece na ficha de **Aceite e conversão em projeto**.

## Aceite e projeto em Energia Solar

Abra **Registrar aceite** na revisão registrada da proposta. Informe quem aceitou, a data e, se disponível, um comprovante em PDF ou imagem de até 3 MB. Cadastro e edição usam os mesmos campos. **Confirmar aceite** aplica a aprovação quando exigida pela empresa. A ficha também mostra se a revisão foi substituída. Os comprovantes ficam disponíveis aos usuários autorizados em Operações e Financeiro na filial.

Após confirmar, use **Converter em projeto** para conferir a revisão aceita, o cliente, a instalação, a potência, a geração estimada e os equipamentos previstos. Informe o responsável da filial, as datas e as tarefas iniciais. Reenviar a mesma conversão recupera o projeto já criado. Os técnicos com a ordem atribuída podem consultar o escopo técnico. O plano permanece editável até o registro da etapa de projeto técnico, que libera a instalação.

## Instalação, tarefas e evidências em Energia Solar

Abra **Agenda de instalação** no menu lateral ou na ficha do projeto registrado. Filtre por período e situação. No recorte do projeto, selecione uma tarefa do plano ou use **Agendar tarefa**. Informe equipe, dia, horário e duração. A agenda confere sobreposição para o responsável da ordem. O mesmo editor registra checklist, relato técnico e até cinco fotos privadas por tarefa, com limite de 3 MB por envio.

Na ficha da tarefa, conclua após registrar checklist e relato, ou cancele com motivo. A etapa de instalação exige pelo menos uma tarefa ativa e a confirmação de todas as tarefas agendadas. Em **Modo de campo**, o responsável pode confirmar as tarefas, salvar checklist, fotos e assinatura no dispositivo e enviar a conclusão pela fila. A sincronização revalida a atribuição e a versão da ordem. O avanço preserva a data, o autor, as tarefas e o registro da instalação para a homologação.

## Documentação técnica do projeto em Energia Solar

Abra a biblioteca pelo menu, pela ficha do projeto registrado ou pelas etapas de homologação e entrega. Use **Novo documento técnico** para cadastrar um memorial, projeto elétrico, comprovante ou termo. Informe título, responsável, revisão de origem e observações. A prévia mostra os dados do documento. PDF, PNG, JPEG e WebP de até 3 MB ficam disponíveis na ficha para visualização e download por usuários autorizados.

O administrador pode publicar a revisão com arquivo conferido. **Nova revisão** reaproveita os campos e o arquivo em um rascunho. Use o mesmo formulário para editar ou substituir o arquivo da nova revisão. **Histórico de revisões** preserva as versões anteriores. A homologação conserva os documentos da tentativa aprovada. O termo de entrega lista as revisões vigentes no registro da entrega.

### Procuração e assinatura do engenheiro

Em **Documentação técnica**, escolha **Novo documento técnico** e selecione **Procuração**. O atalho **Preparar procuração** também abre esse formulário pela homologação. Informe o título e anexe o PDF de até 3 MB. O Tonni usa o responsável do projeto e confere se ele está ativo na filial, tem permissão de Operações e possui perfil de engenheiro com CREA e UF.

O engenheiro abre o PDF na ficha e confirma **Assinar procuração** na própria conta. O histórico mostra o nome, CREA, data e hora e o SHA-256 do PDF. Use **Baixar comprovante de assinatura** para baixar o comprovante separado do arquivo original. A publicação pelo administrador fica disponível após a assinatura. A tentativa de homologação passa a usar a revisão publicada. Uma nova revisão exige nova assinatura.

## Homologação de conexão em Energia Solar

Abra **Nova homologação** pelo projeto com instalação registrada ou pela etapa da ordem. O cadastro e a edição do rascunho usam a mesma página. Informe a distribuidora, o protocolo recebido, a data e o comprovante. Em **Revisar protocolo**, confira os documentos publicados que compõem a tentativa. O registro é manual, com comprovante em PDF ou imagem de até 3 MB.

Use **Registrar pendência** para guardar o retorno da distribuidora. Publique as correções na biblioteca técnica, abra **Preparar reapresentação** e confira a nova tentativa antes de registrar o novo comprovante. A carteira permite buscar também pelos protocolos anteriores. Após anexar a aprovação da distribuidora, abra **Conferir registro na operação**. O Tonni usa o protocolo e os documentos da tentativa aprovada, aplica a aprovação interna configurada e libera a entrega. O termo identifica o protocolo e as datas registradas.

## Entrega técnica em Energia Solar

Em **Implantação e homologação → Padrões do termo de entrega**, o administrador com Operações pode escolher um modelo publicado do tipo **Termo** ou usar o modelo configurado na etapa. A filial pode informar até oito assinantes, com um por linha, incluir campos para duas testemunhas, reservar espaço para rubricas em cada página e definir a qualificação das partes e as cláusulas.

A ficha de entrega captura o padrão ao ser criada. **Prévia do termo** exibe os campos configurados para assinatura em papel. Depois do registro da entrega, **Termo de entrega técnica** abre a emissão pela etapa. A configuração atual vale para as próximas fichas.

Em **Numeração na emissão**, use duas letras no prefixo e escolha o próximo número entre 1 e 999. Com os dois campos vazios, a emissão usa a numeração automática. A prévia deixa a sequência disponível. Ao emitir o PDF, o sistema registra o número, avança a série e disponibiliza o código na ficha, na busca e no link do termo. Ao chegar em 999, escolha outro prefixo para a próxima emissão.

**Compartilhar termo** fica na ficha registrada da entrega. Depois de emitir o PDF, o administrador pode gerar um link para o cliente baixar aquele arquivo. Em **Padrões do termo de entrega**, ajuste a validade de 1 a 365 dias. O prazo inicial é de sete dias e vale para os próximos links. **Gerar novo link** substitui o anterior. **Revogar link** encerra o acesso.

Quando a filial habilitar **Assinatura eletrônica**, emita o PDF e abra **Assinatura eletrônica** na ficha registrada. Informe o nome, o e-mail e a validade de cada signatário. Compartilhe o link individual que o Tonni gerar. O signatário abre o convite, pede o código por e-mail, valida o código, consulta o PDF e confirma o aceite. O sistema registra o horário e gera um comprovante individual que identifica o PDF aceito. O administrador pode baixar o comprovante no histórico ou revogar um convite pendente.

Abra **Entrega técnica e histórico** no menu ou **Preparar entrega técnica** na etapa da ordem. Selecione um projeto com homologação registrada. Informe responsável, recebedor e data a partir da aprovação da distribuidora. Acrescente as observações e, se disponível, um comprovante privado em PDF ou imagem de até 3 MB. O cadastro e a edição usam o mesmo formulário e a edição mantém o comprovante já salvo quando nenhum novo arquivo é selecionado.

Use **Prévia da entrega** para conferir o registro. Marque a documentação como entregue antes de solicitar a confirmação. Se a regra da empresa exigir aprovação interna, a operação permanece em revisão até a decisão. Depois da confirmação, o projeto aparece como **Entregue** e o termo pode ser emitido na ordem. O histórico preserva o protocolo, o comprovante e as revisões publicadas registradas na ficha.

## Integrações da empresa

Em `/{segmento}/integracoes`, escolha uma unidade em que tenha vínculo de administrador. O catálogo combina identidade e convites, relatórios e arquivos e os conectores previstos para o próprio segmento. Cadastro e edição usam o mesmo formulário. Informe ambiente e, se desejar, uma referência como `ref-arquivos-piloto`. A unidade e o conector são definidos no cadastro. Use **Prévia de configuração** para conferir o destino antes de salvar.

Na ficha, escolha **Solicitar verificação**. A fila guarda a revisão, o ambiente, o solicitante e as tentativas. Uma revisão anterior continua no histórico. Uma verificação solicitada para uma configuração substituída termina com o motivo registrado. A fila também revalida o vínculo administrativo. Falhas transitórias têm até três tentativas. Use **Repetir verificação** para abrir uma nova solicitação ligada a uma falha da revisão atual.

O modo **Demonstração** usa dados sintéticos. A verificação do armazenamento gera um PDF de teste, grava, confere e remove o arquivo. Para executar diagnósticos de provedores, configure `Tonni:IntegrationEnvironment` no worker com **Homologação** ou **Produção** conforme o ambiente da instância. Em Desenvolvimento, o armazenamento local pode ser testado em Homologação. Identidade confere a proteção da fila e os parâmetros do e-mail. eSocial confere o leiaute e o certificado da produção restrita. Mapas e PVGIS usam um ponto público de referência quando habilitados. Conectores de piloto sem adaptador ativo registram a situação correspondente.

As credenciais ficam na configuração do servidor. A API `/{segmento}/api/v1/integracoes` usa as mesmas regras da página. A migração que acrescentou `integracao`, `integracao_verificacao` e `integracao_tentativa` usou as versões 25 em Extintores, 27 em SST, 22 em Climatização e Dedetização, 16 em Segurança Eletrônica e 13 em Água e Gás, Energia Solar e Locação. Aplique as migrações e as concessões das contas web e worker antes de atualizar a instância.

## Campos obrigatórios

Em `/{segmento}/configuracao/campos`, o administrador com acesso à matriz cadastra, edita, arquiva e restaura campos personalizados dos formulários de etapa. Cada publicação usa o versionamento do fluxo. A prévia exibe o controle configurado e a comparação mostra os campos e as regras de duas versões. Campos de seleção aceitam uma lista de opções. A obrigatoriedade pode ser permanente ou depender de um valor em um campo existente da mesma etapa. O servidor revalida o formulário da ordem, inclusive no reenvio offline.

Campos de arquivo aceitam PDF, PNG, JPEG, WebP, TXT ou CSV, até 3 MB no total por etapa. Os arquivos ficam na evidência privada da etapa ou da aprovação pendente e passam por verificação antes de serem registrados. O histórico mostra o nome, e o download verifica a ordem, o contexto e as permissões da etapa e gera auditoria. Os dados usam os registros existentes de configuração e evidência do MySQL.

## Ficha da empresa em Segurança Eletrônica

Em **Administração → Dados da empresa**, informe razão social, CPF ou CNPJ, nome fantasia, e-mail comercial, celular ou WhatsApp e endereço. E-mail comercial e celular são exigidos ao gravar a ficha comercial. Administradores consultam os dados. A edição exige vínculo administrativo ativo na matriz.

Abra **Logotipo e aparência** para alterar a identidade visual. **E-mail de acesso** abre o perfil da conta. Se o endereço de acesso estiver pendente, use **Reenviar confirmação do e-mail de acesso** e informe a senha atual. O link segue para o endereço já cadastrado na conta.

## Equipe, perfis e permissões

Em **Segurança Eletrônica**, abra **Equipe e convites → Técnicos** para pesquisar nome ou login e filtrar por unidade e situação. **Novo técnico** abre o convite com perfil Técnico. Após o aceite, **Editar dados** permite registrar celular e CPF para o vínculo da unidade. O CPF é exibido mascarado. Deixe o campo de novo CPF em branco para manter o valor ou use a opção de remover. O campo de celular em branco limpa o contato. **Gerenciar acesso** abre as permissões da unidade para revisar, inativar ou reativar o vínculo.

Em `/{segmento}/equipe`, filtre vínculos e convites por unidade, nome, e-mail e situação. O convite inclui nome, perfil, permissões e mensagem. Um aceite cria os vínculos das unidades selecionadas na mesma transação e usa o mesmo login. O administrador da matriz seleciona as filiais que administra. A tela também permite revogar um convite pendente.

Em SST, a aba **Vínculos** também filtra por login local, nome e empregador. O empregador é a empresa do vínculo de acesso, e a unidade identifica a matriz ou a filial. Clique no cabeçalho para ordenar e escolha 5, 10, 25, 50 ou 100 linhas. A lista contabiliza os vínculos e mostra uma pessoa em cada unidade em que tem cadastro. **Gerenciar acesso** abre o vínculo daquela unidade e permite editar as permissões ou alterar a situação. **Voltar aos usuários** restaura filtros e página. Ao abrir **Novo convite** com uma unidade filtrada, o formulário inicia com essa unidade selecionada.

Em SST, abra **Equipe e convites → Convites** e marque os convites pendentes desejados ou use a caixa de seleção do cabeçalho. **Revogar selecionados** valida todos antes de gravar e preserva os filtros da lista. A mesma operação está disponível em `POST /sst/api/v1/equipe/convites/revogar-selecao`, com uma lista de até 25 identificadores no corpo. Para um convite já aceito, gerencie o acesso de cada unidade na aba **Vínculos**. A auditoria registra o aceite e a revogação nos respectivos contextos. Em SST, o aceite de convites antigos também preserva o fluxo específico de **Autorizações clínicas**.

`/{segmento}/perfis` mostra os padrões de Administrador e Técnico da unidade. `/{segmento}/permissoes` permite revisar e salvar esses padrões e gerenciar o vínculo de cada pessoa. Carregar um padrão preenche o formulário antes de salvar. Alterações de perfil padrão valem quando aplicadas a um convite ou vínculo. Alterações de vínculo passam a valer na próxima requisição. Em SST, novas concessões clínicas passam pela página **Autorizações clínicas**. O registro de auditoria guarda a observação digitada pelo administrador.

Em Climatização, **Perfis de acesso → Modelos de acesso da unidade** lista modelos por situação e busca. Cadastro e edição usam o mesmo formulário. Informe nome, descrição, situação e as áreas permitidas para o perfil Administrador ou Técnico. Na ficha, **Convidar com este modelo** abre o formulário com a revisão selecionada. Na edição de um vínculo, a seleção oferece os modelos ativos da unidade do vínculo. [Modelos de acesso e convites de Climatização](operacao.md#modelos-de-acesso-e-convites-de-climatização)

A atualização do MySQL acrescenta `convite_unidade`, `perfil_permissao`, campos de nome e mensagem do convite, versão do vínculo e observação da auditoria. Convites já emitidos continuam vinculados à unidade original. O esquema chega à versão 11 em sete segmentos e 14 em Segurança Eletrônica.

## Auditoria de Climatização

O administrador abre **Auditoria** pela área administrativa. Também pode entrar por **Auditoria do cliente** na ficha, com o cliente da filial preenchido. Faça o recorte pelas datas, pelo tipo, pelo resultado e pelo cliente. A lista mostra data, autor, item, ação, mudanças registradas e resultado. Escolha 10, 25, 50 ou 100 eventos por página. **Remover filtro de cliente** conserva os demais filtros. **Exportar planilha (CSV)** inclui todas as páginas do recorte e gera um evento de auditoria. [Operação](operacao.md#auditoria-de-climatização)

## Documentos por etapa

Em `/{segmento}/configuracao/emissao`, o administrador com acesso à matriz escolhe a revisão ativa de um modelo compatível com o tipo de documento. A escolha publica uma versão para novas ordens. Uma ordem existente mantém a configuração anterior, inclusive quando o modelo recebe uma nova revisão ou é arquivado. O modelo padrão é usado quando a etapa não tem revisão selecionada.

A ordem abre **Documentos da operação**, e a etapa abre **Documentos da etapa**. A prévia em PDF pode ser consultada após o registro das etapas de origem. A emissão registra autor, data, hora, evento de origem e revisão, além do próprio PDF privado. Uma nova solicitação para o mesmo evento recupera a emissão existente. As devoluções parciais de Locação geram recibos correspondentes a cada evento. O ASO inclui os dados do exame e do profissional autorizado e fica disponível para revisão e assinatura. O conteúdo do prontuário fica fora desse PDF.

A migração acrescenta a tabela `ordem_documento` a cada segmento e vincula a emissão ao evento com empresa, filial e ordem. O esquema usa a versão 10 em sete segmentos e 13 em Segurança Eletrônica. A aplicação recebe permissões de consulta e inclusão nessa tabela. A prévia, a emissão e o download registram auditoria.

O roteiro `node tests/crud-http.mjs` verifica as ações em um ambiente de teste isolado. Inclui a proteção contra edição com versão antiga, o isolamento por filial e a preservação do histórico após arquivamento ou cancelamento.
