# Ordemio

## Acesso e escopo

- **Categoria** · Climatização.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 14 dias..
- **Acesso observado** · Painel acessado. O inventário identifica os destinos observados e os limites exibidos pela oferta disponível.
- **Prazo observado** · 14 dias anunciados na criação da conta.
- **Perfil confirmado** · Perfil padrão da conta de avaliação.
- **Limites observados** · 1 destinos abriram uma indicação de plano, assinatura ou recurso futuro.
- **Fontes oficiais** · [Entrada](https://app.ordemio.com.br/auth/cadastro) · [Oferta e funções anunciadas](https://ordemio.com.br/climatizacao-pmoc).

## Inventário de telas

### P-01 · Criar conta · Ordemio

**Caminho** · [Abrir entrada oficial](https://app.ordemio.com.br/auth/cadastro).

**Seções visíveis** · Crie sua conta grátis.

**Ações e controles visíveis** · Criar minha conta.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Seu nome * | text | Indicado como obrigatório | Limite indicado de 140 caracteres |
| Nome da empresa * | text | Indicado como obrigatório | Limite indicado de 160 caracteres |
| E-mail * | email | Indicado como obrigatório | A confirmar |
| WhatsApp com DDD * | tel | Indicado como obrigatório | Limite indicado de 20 caracteres |
| Senha * | password | Indicado como obrigatório | A confirmar |
| Confirmar senha * | password | Indicado como obrigatório | A confirmar |
| Mostrar senhas | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| O-01 | [Tela inicial](#o-01-tela-inicial) | Observado na interface |
| O-02 | [Nova ordem](#o-02-nova-ordem) | Observado na interface |
| O-03 | [Ordens de serviço](#o-03-ordens-de-servico) | Observado na interface |
| O-04 | [Orçamentos](#o-04-orcamentos) | Observado na interface |
| O-05 | [Agenda](#o-05-agenda) | Observado na interface |
| O-06 | [Clientes](#o-06-clientes) | Observado na interface |
| O-07 | [Produtos](#o-07-produtos) | Observado na interface |
| O-08 | [Serviços](#o-08-servicos) | Observado na interface |
| O-09 | [Configurações](#o-09-configuracoes) | Observado na interface |
| O-10 | [Assinar](#o-10-assinar) | Limite de plano, contratação ou disponibilidade |
| O-11 | [Configurar minha empresa](#o-11-configurar-minha-empresa) | Observado na interface |
| O-12 | [+](#o-12-) | Observado na interface |
| O-13 | [Novo orçamento](#o-13-novo-orcamento) | Observado na interface |
| O-14 | [Conta](#o-14-conta) | Observado na interface |
| O-15 | [Equipe](#o-15-equipe) | Observado na interface |
| O-16 | [Integrações](#o-16-integracoes) | Observado na interface |
| O-17 | [Notificações](#o-17-notificacoes) | Observado na interface |
| O-18 | [Segurança](#o-18-seguranca) | Observado na interface |
| O-19 | [Novo cliente](#o-19-novo-cliente) | Observado na interface |
| O-20 | [Lista com cliente fictício](#o-20-lista-com-cliente-ficticio) | Observado na interface |
| O-21 | [Resultado do teste de rascunho](#o-21-resultado-do-teste-de-rascunho) | Observado na interface |

<a id="o-01-tela-inicial"></a>

#### O-01 · Tela inicial

**Destino** · [Tela observada](https://app.ordemio.com.br/).

**Seções visíveis** · Visão geral · O.S. ABERTAS · AGENDADAS · EM ANDAMENTO · CONCLUÍDAS · Volume por etapa · Distribuição por status · Funil de orçamentos · Ordens de Serviço recentes · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

**Colunas observadas** · ID / O.S., CLIENTE, SERVIÇO, ENTRADA, STATUS, VALOR, VALOR PAGO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-01.png)

<a id="o-02-nova-ordem"></a>

#### O-02 · Nova ordem

**Destino** · [Tela observada](https://app.ordemio.com.br/ordens/nova).

**Seções visíveis** · Nova Ordem de Serviço · Cliente e atendimento · Endereço do atendimento · Itens e serviços · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Cadastrar novo cliente · Usar endereço do cadastro · Atualizar mapa · − · Adicionar item · Cadastrar novo · Remover · Salvar rascunho · Salvar OS · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Digite nome, CPF/CNPJ, email ou telefone | text | A confirmar | A confirmar |
| Agendamento | datetime-local | A confirmar | A confirmar |
| Título * | text | Indicado como obrigatório | Limite indicado de 180 caracteres |
| Descrição | textarea | A confirmar | A confirmar |
| CEP | text | A confirmar | A confirmar |
| Rua / Avenida | text | A confirmar | A confirmar |
| Número | text | A confirmar | A confirmar |
| Complemento | text | A confirmar | A confirmar |
| Bairro | text | A confirmar | A confirmar |
| Cidade | text | A confirmar | A confirmar |
| UF | text | A confirmar | Limite indicado de 2 caracteres |
| Buscar produto ou serviço por nome, código ou categoria... | text | A confirmar | A confirmar |
| item_kind[] | select-one | A confirmar | Serviço, Produto, Manual |
| Buscar produto, serviço ou digitar descrição | text | Indicado como obrigatório | A confirmar |
| item_quantity[] | number | A confirmar | A confirmar |
| item_price[] | number | A confirmar | A confirmar |
| Observação visível ao cliente | textarea | A confirmar | A confirmar |
| Observação interna | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/O-02.png)

<a id="o-03-ordens-de-servico"></a>

#### O-03 · Ordens de serviço

**Destino** · [Tela observada](https://app.ordemio.com.br/ordens/).

**Seções visíveis** · Ordens de Serviço · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

**Colunas observadas** · Nº OS, CLIENTE, TÍTULO, STATUS, DATA, VALOR, VALOR PAGO, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por número, cliente, título, status ou valor... | search | A confirmar | A confirmar |

[Captura da tela](capturas/O-03.png)

<a id="o-04-orcamentos"></a>

#### O-04 · Orçamentos

**Destino** · [Tela observada](https://app.ordemio.com.br/orcamentos/).

**Seções visíveis** · Orçamentos · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

**Colunas observadas** · NÚMERO, CLIENTE, TÍTULO, VALIDADE, STATUS, VALOR, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por número, cliente, título, status ou valor... | search | A confirmar | A confirmar |

[Captura da tela](capturas/O-04.png)

<a id="o-05-agenda"></a>

#### O-05 · Agenda

**Destino** · [Tela observada](https://app.ordemio.com.br/agenda/).

**Seções visíveis** · Agenda · Novembro de 2026 · Próximos atendimentos · Legenda · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-05.png)

<a id="o-06-clientes"></a>

#### O-06 · Clientes

**Destino** · [Tela observada](https://app.ordemio.com.br/clientes).

**Seções visíveis** · Clientes · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

**Colunas observadas** · CLIENTE, CPF/CNPJ, CONTATO, CIDADE, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por nome, CPF/CNPJ, e-mail, telefone ou cidade... | search | A confirmar | A confirmar |

[Captura da tela](capturas/O-06.png)

<a id="o-07-produtos"></a>

#### O-07 · Produtos

**Destino** · [Tela observada](https://app.ordemio.com.br/catalogo/produtos).

**Seções visíveis** · Produtos · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Novo produto · Fechar onboarding · Open chat window.

**Colunas observadas** · PRODUTO, CÓDIGO, CATEGORIA, UNIDADE, CUSTO, PREÇO DE VENDA, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por nome, código ou categoria... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-07.png)

<a id="o-08-servicos"></a>

#### O-08 · Serviços

**Destino** · [Tela observada](https://app.ordemio.com.br/catalogo/servicos).

**Seções visíveis** · Serviços · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Novo serviço · Fechar onboarding · Open chat window.

**Colunas observadas** · SERVIÇO, CÓDIGO, CATEGORIA, UNIDADE, VALOR, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por nome, código ou categoria... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-08.png)

<a id="o-09-configuracoes"></a>

#### O-09 · Configurações

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Dados da conta · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Salvar alterações · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Nome completo | text | Indicado como obrigatório | A confirmar |
| E-mail de acesso | email | Indicado como obrigatório | A confirmar |
| Perfil | text | A confirmar | A confirmar |
| Empresa | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-09.png)

<a id="o-10-assinar"></a>

#### O-10 · Assinar

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

O destino exibiu uma indicação de plano, contratação ou disponibilidade futura. O fluxo funcional correspondente ficou sem validação.

**Seções visíveis** · Configurações · Um plano para cada momento da sua empresa · Plano Solo · Plano Pro · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Mensal · Anual -20% · Assinar Solo anual · Assinar Pro anual · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-10.png)

<a id="o-11-configurar-minha-empresa"></a>

#### O-11 · Configurar minha empresa

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Dados da empresa · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Salvar empresa · Fechar onboarding · Concluí esta etapa · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Nome da empresa | text | Indicado como obrigatório | A confirmar |
| Razão social | text | A confirmar | A confirmar |
| CNPJ | text | A confirmar | Limite indicado de 18 caracteres |
| Sequência atual de OS | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-11.png)

<a id="o-12-"></a>

#### O-12 · +

**Destino** · [Tela observada](https://app.ordemio.com.br/ordens/nova).

**Seções visíveis** · Nova Ordem de Serviço · Cliente e atendimento · Endereço do atendimento · Itens e serviços · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Cadastrar novo cliente · Usar endereço do cadastro · Atualizar mapa · − · Adicionar item · Cadastrar novo · Remover · Salvar rascunho · Salvar OS · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Digite nome, CPF/CNPJ, email ou telefone | text | A confirmar | A confirmar |
| Agendamento | datetime-local | A confirmar | A confirmar |
| Título * | text | Indicado como obrigatório | Limite indicado de 180 caracteres |
| Descrição | textarea | A confirmar | A confirmar |
| CEP | text | A confirmar | A confirmar |
| Rua / Avenida | text | A confirmar | A confirmar |
| Número | text | A confirmar | A confirmar |
| Complemento | text | A confirmar | A confirmar |
| Bairro | text | A confirmar | A confirmar |
| Cidade | text | A confirmar | A confirmar |
| UF | text | A confirmar | Limite indicado de 2 caracteres |
| Buscar produto ou serviço por nome, código ou categoria... | text | A confirmar | A confirmar |
| item_kind[] | select-one | A confirmar | Serviço, Produto, Manual |
| Buscar produto, serviço ou digitar descrição | text | Indicado como obrigatório | A confirmar |
| item_quantity[] | number | A confirmar | A confirmar |
| item_price[] | number | A confirmar | A confirmar |
| Observação visível ao cliente | textarea | A confirmar | A confirmar |
| Observação interna | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/O-12.png)

<a id="o-13-novo-orcamento"></a>

#### O-13 · Novo orçamento

**Destino** · [Tela observada](https://app.ordemio.com.br/orcamentos/novo).

**Seções visíveis** · Novo orçamento · Itens do orçamento · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Item manual · Produtos e serviços · Salvar orçamento · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar nome, CPF/CNPJ, email ou telefone... | text | A confirmar | A confirmar |
| Título do orçamento * | text | Indicado como obrigatório | A confirmar |
| Validade | date | A confirmar | A confirmar |
| Tipo de descontoR$% | select-one | A confirmar | R$, % |
| Desconto | number | A confirmar | A confirmar |
| Observações | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/O-13.png)

<a id="o-14-conta"></a>

#### O-14 · Conta

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Dados da conta · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Salvar alterações · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Nome completo | text | Indicado como obrigatório | A confirmar |
| E-mail de acesso | email | Indicado como obrigatório | A confirmar |
| Perfil | text | A confirmar | A confirmar |
| Empresa | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-14.png)

<a id="o-15-equipe"></a>

#### O-15 · Equipe

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Equipe · Usuários da conta · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Adicionar usuário · Fechar onboarding · Open chat window.

**Colunas observadas** · USUÁRIO, PERFIL, CRIADO EM, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-15.png)

<a id="o-16-integracoes"></a>

#### O-16 · Integrações

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Gateways de pagamento · Asaas · Stripe · Mercado Pago · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |

[Captura da tela](capturas/O-16.png)

<a id="o-17-notificacoes"></a>

#### O-17 · Notificações

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Preferências de notificações · Orçamentos · Ordens de Serviço · Cobranças · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Salvar preferências · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Novo orçamento criado | checkbox | A confirmar | A confirmar |
| Orçamento aprovado pelo cliente | checkbox | A confirmar | A confirmar |
| Orçamento recusado pelo cliente | checkbox | A confirmar | A confirmar |
| Nova OS criada | checkbox | A confirmar | A confirmar |
| OS concluída | checkbox | A confirmar | A confirmar |
| Pagamento recebido | checkbox | A confirmar | A confirmar |
| Pagamento em atraso | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/O-17.png)

<a id="o-18-seguranca"></a>

#### O-18 · Segurança

**Destino** · [Tela observada](https://app.ordemio.com.br/configuracoes).

**Seções visíveis** · Configurações · Alterar senha · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Atualizar senha · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Senha atual | password | Indicado como obrigatório | A confirmar |
| Nova senha | password | Indicado como obrigatório | A confirmar |
| Confirmar nova senha | password | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/O-18.png)

<a id="o-19-novo-cliente"></a>

#### O-19 · Novo cliente

**Destino** · [Tela observada](https://app.ordemio.com.br/clientes).

**Seções visíveis** · Clientes · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Fechar onboarding · Open chat window.

**Colunas observadas** · CLIENTE, CPF/CNPJ, CONTATO, CIDADE, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por nome, CPF/CNPJ, e-mail, telefone ou cidade... | search | A confirmar | A confirmar |

[Captura da tela](capturas/O-19.png)

<a id="o-20-lista-com-cliente-ficticio"></a>

#### O-20 · Lista com cliente fictício

**Destino** · [Tela observada](https://app.ordemio.com.br/clientes).

**Seções visíveis** · Clientes · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Editar cliente · Apagar cliente · Fechar onboarding · Open chat window.

**Colunas observadas** · CLIENTE, CPF/CNPJ, CONTATO, CIDADE, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Buscar por nome, CPF/CNPJ, e-mail, telefone ou cidade... | search | A confirmar | A confirmar |

[Captura da tela](capturas/O-20.png)

<a id="o-21-resultado-do-teste-de-rascunho"></a>

#### O-21 · Resultado do teste de rascunho

**Destino** · [Tela observada](https://app.ordemio.com.br/ordens/dc22355c-6983-4680-8716-d62bae634b86).

**Seções visíveis** · OS-000001 · Informações · Itens e serviços · Histórico · Compartilhar · Complete os dados da sua empresa.

**Ações e controles visíveis** · Sair da conta · Modo Rua CAMPO · JO · Concluir OS · Gerar link público Cria o acesso digital seguro da OS · Enviar Email Escolher destinatário · Solicitar assinatura por link Envia ao cliente o link para assinar remotamente · Criar Cobrança Gerar cobrança de R$ 0,00 · Fechar onboarding · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Buscar OS, cliente, documento... | text | A confirmar | A confirmar |
| Status da OS | select-one | A confirmar | Aberta, Agendada, Em andamento, Concluída |
| assigned_user_id | select-one | A confirmar | Não atribuído, [dado de cadastro] |

[Captura da tela](capturas/O-21.png)

## Funções e fluxos combinados

O painel autenticado mostra ordens, orçamentos, agenda, clientes, produtos e serviços, configurações e Modo Rua.

**Fluxo investigado** · Abertura de ordem → execução → fotos → encerramento.

**Procedimento e verificações** · Através de cliente e serviço fictícios, abra uma ordem e verifique quais dados são copiados para a ficha, agenda e painel. Confira a diferença entre concluir no administrativo e no Modo Rua onde o teste permitir.

**Resultado** · O cadastro fictício Cliente Teste 01 apareceu na lista de clientes. A ordem fictícia ficou visível na listagem de ordens.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → ordem em rascunho | Cadastro fictício confirmado na lista | Selecione o resultado no preenchimento automático. Informe o título e salve o rascunho. Confira a ordem na lista. | A ordem fictícia apareceu na listagem. |
| Ordem → execução → evidências | Ordem existente e técnico autorizado | Confira atribuição, status, fotos, assinatura e prévia de encerramento. Observe quais campos bloqueiam a conclusão. | Percurso pendente de gravação e encerramento. |

## Pendências de cobertura

- Painel acessado. O inventário identifica os destinos observados e os limites exibidos pela oferta disponível.
- No teste inicial, digitar o nome do cliente sem selecionar a opção do cadastro não gravou a ordem. Depois de selecionar Cliente Teste 01 na lista de sugestões, a ordem de teste apareceu na listagem. Os passos ficam em O-02, O-19 a O-21 e O-03.
- Conferir formulários condicionais, perfis adicionais e portais web, quando oferecidos.
