# Vizum

## Acesso e escopo

- **Categoria** · Óticas.
- **Conferência** · 01/12/2026.
- **Modalidade** · Teste web de 30 dias anunciado na página de planos.
- **Acesso observado** · E-mail confirmado e login aceito. A sessão mostrou a escolha do plano e os checkouts dos testes Profissional e Básico. Ambos solicitaram método de pagamento para ativar o teste. O painel operacional ficou pendente.
- **Perfil confirmado** · Conta confirmada com seleção de plano disponível. Perfil operacional ainda pendente.
- **Fontes oficiais** · [Cadastro](https://vizum.app/sign-up) · [Central de ajuda](https://vizum.app/help-center) · [Planos](https://vizum.app/landing/pricing).

## Inventário de telas

Os rótulos seguem a interface. A indicação de obrigatoriedade descreve o que o formulário mostra ou declara. A validação após envio é registrada quando foi possível exercitá-la.

<a id="p-01"></a>

### P-01 · Criar conta no Visum

**Caminho** · [Tela observada](https://vizum.app/sign-up).

**Seções visíveis** · Cadastro.

**Ações e controles visíveis** · Criar Conta · Entrar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nome | texto | A confirmar em submissão | Nome completo |
| Email | email | A confirmar em submissão | Endereço de e-mail |
| Senha | password | A confirmar em submissão | Conteúdo mascarado |
| Confirmar Senha | password | A confirmar em submissão | Repete a senha |

[Captura da tela](capturas/P-01.jpg)

<a id="p-02"></a>

### P-02 · Entrar no Visum

**Caminho** · [Tela observada](https://vizum.app/sign-in).

**Seções visíveis** · Acesso.

**Ações e controles visíveis** · Entrar · Esqueceu sua senha? · Criar conta.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Email | email | Solicitado para entrar | E-mail da conta |
| Senha | password | Solicitado para entrar | Senha da conta |
| Botão ao lado da senha | botão sem rótulo textual | Opcional | Controle observado ao lado do campo de senha |

[Captura da tela](capturas/P-02.jpg)

<a id="p-03"></a>

### P-03 · Esqueceu sua senha?

**Caminho** · [Tela observada](https://vizum.app/forgot-password).

**Seções visíveis** · Recuperação de acesso.

**Ações e controles visíveis** · Enviar Link de Redefinição · Voltar para o login.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Email | email | Solicitado para enviar | E-mail da conta |

[Captura da tela](capturas/P-03.jpg)

<a id="p-04"></a>

### P-04 · Central de Ajuda

**Caminho** · [Tela observada](https://vizum.app/help-center).

**Seções visíveis** · Guias populares · Tópicos por área.

**Ações e controles visíveis** · Abrir guia · Selecionar pergunta sugerida.

O índice inclui caminhos para os guias e sugestões de perguntas.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Pergunte qualquer coisa | campo de consulta | A confirmar | Sugestões sobre vendas, clientes, agenda, fiscal, estoque, equipe e Kanban |

[Captura da tela](capturas/P-04.jpg)

<a id="p-05"></a>

### P-05 · Planos

**Caminho** · [Tela observada](https://vizum.app/landing/pricing).

**Seções visíveis** · Básico · Profissional · Enterprise · Perguntas frequentes.

**Ações e controles visíveis** · Mensal · Anual · Iniciar Teste Grátis (30 dias).

Troca de ciclo atualiza os valores mostrados. O botão de teste aponta para a entrada, com link para criação de conta.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Mensal / Anual | seleção de ciclo | Opcional | Mensal exibido inicialmente |

[Captura da tela](capturas/P-05.jpg)

<a id="p-06"></a>

### P-06 · Apresentação e exemplos

**Caminho** · [Tela observada](https://vizum.app/landing).

**Seções visíveis** · Pedidos · Produção · Portal do cliente · Recursos · Planos.

**Ações e controles visíveis** · Solicitar demo · Abrir recurso · Iniciar teste.

Tabela ilustrativa de pedidos e exemplos de quadro e portal. A disponibilidade operacional precisa ser confirmada no ambiente de teste.

[Captura da tela](capturas/P-06.jpg)

<a id="p-07"></a>

### P-07 · Verifique seu Email

**Caminho** · [Tela observada](https://vizum.app/verification-pending).

**Seções visíveis** · Endereço de destino do e-mail · Link válido por 24 horas.

**Ações e controles visíveis** · Reenviar Email de Verificação · Voltar para Login.

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| S-01 | [Escolha de plano após a verificação](#s-01) | Etapa de ativação observada |
| S-02 | [Teste Profissional · Checkout com cartão](#s-02) | Etapa de ativação observada |
| S-03 | [Teste Básico · Checkout com cartão](#s-03) | Etapa de ativação observada |

<a id="s-01"></a>

#### S-01 · Escolha de plano após a verificação

**Destino** · [Tela observada](https://vizum.app/choose-plan).

**Seções visíveis** · Escolha o Plano Ideal para sua Ótica · Perguntas Frequentes · O que é o Visum? · Pra quem é o Visum? · Como os relatórios de IA funcionam? · Qual o tempo médio de suporte? · O que são insights semanais? · Consigo mudar o plano depois? · Consigo exportar meus dados? · Consigo importar meus dados?.

**Ações e controles visíveis** · Mensal · Anual · Iniciar Teste Grátis (30 dias) · O que é o Visum? · Pra quem é o Visum? · Como os relatórios de IA funcionam? · Qual o tempo médio de suporte? · O que são insights semanais? · Consigo mudar o plano depois? · Consigo exportar meus dados? · Consigo importar meus dados?.

**Comportamento observado** · O painel redireciona para a escolha do teste. Foram mostrados Básico, Profissional e Enterprise.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Ciclo de cobrança | alternância | Opcional | Mensal ou Anual |
| Plano | seleção | Para iniciar teste | Básico, Profissional ou Enterprise |

[Captura da tela](capturas/S-01.jpg)

<a id="s-02"></a>

#### S-02 · Teste Profissional · Checkout com cartão

**Destino** · [Checkout Stripe](https://checkout.stripe.com/) · sessão vinculada ao plano.

**Seções visíveis** · LORRAM DESENVOLVIMENTO DE SISTEMAS LTDA · Testar Plano Pro.

**Ações e controles visíveis** · Voltar · Iniciar teste · Apple Pay · Link · Salvar as minhas informações para checkout mais rápido.

**Comportamento observado** · O teste exibiu 30 dias grátis e cobrança recorrente de R$ 550,00/mês após o período. A condição autorizada era testar sem cadastrar cartão.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| E-mail | e-mail | Somente leitura | Preenchido com o e-mail confirmado |
| Número do cartão | cartão | Exigido pelo checkout | Cartão para ativação |
| Validade | data de validade do cartão | Exigido pelo checkout | Mês/ano |
| Código de segurança | código do cartão | Exigido pelo checkout | Campo de segurança |
| Nome no cartão | texto | Exigido pelo checkout | Titular do cartão |
| País | seleção | A confirmar | Dados de cobrança |

<a id="s-03"></a>

#### S-03 · Teste Básico · Checkout com cartão

**Destino** · [Checkout Stripe](https://checkout.stripe.com/) · sessão vinculada ao plano.

**Seções visíveis** · Teste Básico · 30 dias grátis.

**Ações e controles visíveis** · Voltar · Iniciar teste · Apple Pay · Link · Salvar as minhas informações para checkout mais rápido.

**Comportamento observado** · A tela do teste Básico também redirecionou para o checkout. O valor após o teste é R$ 250,00 por mês.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| E-mail | e-mail | Somente leitura | Preenchido com o e-mail confirmado |
| Número do cartão | cartão | Exigido pelo checkout | Cartão para ativação |
| Validade | data de validade do cartão | Exigido pelo checkout | Mês/ano |
| Código de segurança | código do cartão | Exigido pelo checkout | Campo de segurança |
| Nome no cartão | texto | Exigido pelo checkout | Titular do cartão |
| País | seleção | A confirmar | Dados de cobrança |

[Captura da tela](capturas/S-03.jpg)

## Destinos internos documentados

O acesso autenticado chegou à seleção de plano. O ambiente operacional depende da ativação do teste pelo fornecedor.

### Organização, clientes e agenda

| Referência | Tela ou estado documentado | Caminho descrito | Campos, filtros e indicadores | Regras, ações e efeitos | Fonte oficial |
|---|---|---|---|---|---|
| <a id="d-01"></a>D-01 | Onboarding e painel inicial | Entrar após verificação do e-mail | Organização, visão de vendas, agenda, atividade recente e indicadores | A ajuda condiciona a entrada no painel à verificação. A tela fica pendente de teste. | [Vizum](https://vizum.app/help-center/primeiros-passos) |
| <a id="d-02"></a>D-02 | Configurar a ótica | Assistente após login | Nome da ótica, endereço, dados de contato e plano | Organização é a base para a equipe e o escopo da loja. Etapas e obrigatoriedade aguardam a primeira sessão. | [Vizum](https://vizum.app/help-center/inicio-rapido) |
| <a id="d-03"></a>D-03 | Lista e cadastro de clientes | Clientes → Novo Cliente | Nome, telefone e e-mail mencionados; busca, colunas e campos adicionais a confirmar | Cadastro pode anteceder venda ou ser aberto a partir dela. | [Vizum](https://vizum.app/help-center/inicio-rapido) |
| <a id="d-04"></a>D-04 | Histórico e receitas do cliente | Clientes → histórico e receitas | Histórico de compras, receitas e vínculo com cliente; campos específicos do editor na ficha a confirmar | O índice aponta guias separados, atualmente com HTTP 404. A grade da venda é uma fonte distinta para campos de lente. | [Vizum](https://vizum.app/help-center/primeiros-passos) |
| <a id="d-05"></a>D-05 | Novo agendamento | Agendamentos → Novo Agendamento | Cliente novo ou existente, data, horário, tipo de exame e observações | O resultado do exame pode ser vinculado a uma nova venda para reaproveitar especificações de lentes. | [Vizum](https://vizum.app/help-center/agendar-consulta) |
| <a id="d-06"></a>D-06 | Calendário | Agendamentos → calendário | Dia, semana e mês; agendamentos da ótica | Alternar a visualização muda o agrupamento do mesmo conjunto. Campos do editor de disponibilidade seguem pendentes. | [Vizum](https://vizum.app/help-center/agendar-consulta) |
| <a id="d-07"></a>D-07 | Lista de exames | Agendamentos → Lista de Exames | Cliente, data, hora, observações do profissional e status agendado, realizado ou cancelado | Ao concluir o exame, verificar como a seleção chega à venda e quais dados são reaproveitados. | [Vizum](https://vizum.app/help-center/agendar-consulta) |
| <a id="d-08"></a>D-08 | Horários e fila | Agendamentos → horários ou fila do dia | Horário disponível, ordem de chegada e situação de atendimento | Funções anunciadas. Etiquetas, campos de edição e regras de conflito precisam de observação. | [Vizum](https://vizum.app/landing/features/appointments) |

### Vendas, produção e estoque

| Referência | Tela ou estado documentado | Caminho descrito | Campos, filtros e indicadores | Regras, ações e efeitos | Fonte oficial |
|---|---|---|---|---|---|
| <a id="d-09"></a>D-09 | Lista de pedidos e vendas | Vendas → Pedidos | Colunas ilustradas OS, Data, Status, Cliente e Valor; histórico citado | Conferir filtros, detalhe e variantes de listagem no painel. Ilustração cita montagem, pronto, entregue e cancelado. | [Vizum](https://vizum.app/landing/features/sales) |
| <a id="d-10"></a>D-10 | Nova venda e orçamento | Vendas → Nova Venda | Cliente novo ou existente, armação de estoque ou nova, marca, modelo, cor e valor; lente, material, tratamentos, esférico, cilíndrico, eixo e adição | Tipo de lente inclui monofocal, bifocal e progressiva. O fornecedor descreve o fluxo desde o orçamento, com campos próprios de orçamento ainda a confirmar. | [Vizum](https://vizum.app/help-center/criar-venda) |
| <a id="d-11"></a>D-11 | Registrar pagamentos | Nova Venda → pagamento | Dinheiro, Pix, crédito parcelável, débito e boleto; possibilidade de dividir entre formas | Confirmar valor e número de parcelas no painel. A ajuda descreve estado pendente enquanto aguarda pagamento. | [Vizum](https://vizum.app/help-center/criar-venda) |
| <a id="d-12"></a>D-12 | Detalhe e documentos da venda | Vendas → pedido → documentos | Informações do pedido, status, ordem de serviço, recibo e NFS-e | A OS e o recibo são saídas citadas; a documentação descreve uma sequência de pendente, em produção, pronto e entregue. | [Vizum](https://vizum.app/help-center/criar-venda) |
| <a id="d-13"></a>D-13 | Kanban de produção | Ferramentas → Controle de Produção | Cartão da OS, tags, etapa e contagem; exemplos Aguardando lentes, Montagem, Conferência e Pronto | Arraste entre etapas e filtros por laboratório são anunciados. Confirmar permissões e transições bloqueadas. | [Vizum](https://vizum.app/landing/features/production-control) |
| <a id="d-14"></a>D-14 | Métricas e etiquetas de produção | Controle de Produção → visão geral | Etapa, tempo médio, gargalos, finalizações e etiquetas personalizadas | As métricas resumem o quadro e seus atrasos. Formulário de etiquetas aguarda sessão de teste. | [Vizum](https://vizum.app/landing/features/production-control) |
| <a id="d-15"></a>D-15 | Portal do cliente | Link associado à OS | Número do pedido, cliente e situação; etapas publicadas ao cliente | A apresentação ilustra atualização do andamento. Verificar criação do link e campos que a loja publica. | [Vizum](https://vizum.app/landing/features/production-control) |
| <a id="d-16"></a>D-16 | Cadastro de armação | Estoque → Armações → Nova Armação | Marca, modelo, cor, material, aro, ponte, haste, preços de custo e venda e quantidade | A retirada da venda afeta o saldo, conforme a ajuda. Confirmar unidades e campos obrigatórios. | [Vizum](https://vizum.app/help-center/gerenciar-estoque) |
| <a id="d-17"></a>D-17 | Cadastro de lente | Estoque → Lentes → Nova Lente | Tipo, material, tratamentos e valores; grau e fornecedor na organização de estoque anunciada | A lista de opções é reaproveitada nas vendas e pedidos quando o cadastro estiver vinculado. | [Vizum](https://vizum.app/help-center/gerenciar-estoque) |
| <a id="d-18"></a>D-18 | Movimentos e alertas | Estoque → ajuste ou histórico | Entrada/saída, quantidade, limite de estoque baixo e histórico | A ajuda cita atualização de estoque ao vender e ajustes manuais. Conferir tratamento de cancelamento e devolução. | [Vizum](https://vizum.app/help-center/gerenciar-estoque) |
| <a id="d-19"></a>D-19 | Pedido de lentes | Ferramentas → Pedido de Lentes | Fornecedor, pedido, situação e itens; campos específicos de envio a confirmar | Guia geral descreve pedido a fornecedor e acompanhamento. O artigo específico retorna 404; vínculo exato com a venda e o Kanban está pendente. | [Vizum](https://vizum.app/help-center/gerenciar-estoque) |
| <a id="d-20"></a>D-20 | Relatórios de estoque | Estoque → relatórios | Mais vendidos, estoque por categoria, valor total e estoque baixo | Informações documentadas; período, filtros e ações de exportação precisam ser conferidos. | [Vizum](https://vizum.app/help-center/gerenciar-estoque) |

### Financeiro, equipe e integrações

| Referência | Tela ou estado documentado | Caminho descrito | Campos, filtros e indicadores | Regras, ações e efeitos | Fonte oficial |
|---|---|---|---|---|---|
| <a id="d-21"></a>D-21 | Controle de caixa e movimentos | Caixa | Entradas de venda, saídas manuais e fechamento citados; campos e regras aguardam observação | A página oficial marca o controle de caixa como “Em breve” e descreve a rotina na mesma página. Verificar se o teste tem caixa e quais ações estão liberadas. | [Vizum](https://vizum.app/landing/features/cash-control) |
| <a id="d-22"></a>D-22 | Emissão fiscal | Venda → gerar nota | Venda, itens, tomador, código do serviço, valor, ISS e valor líquido na ilustração de NFS-e | A oferta diferencia NF-e de mercadoria e NFS-e de serviço. A vinculação automática é anunciada; verificar plano, dados obrigatórios e ambiente antes de reproduzir. | [Vizum](https://vizum.app/landing/features/nfe) |
| <a id="d-23"></a>D-23 | Lista fiscal e configuração | Fiscal → notas e configurações | Data, tomador, valor e situação na amostra de NFS-e; campos de configuração a confirmar | Guias específicos retornam 404. Certificado, tributos, condições de envio e cancelamento dependem de observação. | [Vizum](https://vizum.app/landing/features/nfe) |
| <a id="d-24"></a>D-24 | Painel, resumos e relatórios | Dashboard ou Relatórios | Período, vendas, despesas, lucro, ticket, produção, tendências e desempenho da equipe | Resumos e comparativos entre períodos são anunciados. A ajuda lista relatórios Geral, Vendas, Clientes e Equipe, cujos guias específicos retornam 404. | [Vizum](https://vizum.app/landing/features/insights) |
| <a id="d-25"></a>D-25 | Equipe e convite | Configurações → Equipe → Convidar Membro | E-mail, papel e permissões iniciais | Ação envia convite e cria possibilidade de acesso; precisa de destinatário de teste. | [Vizum](https://vizum.app/help-center/permissoes-de-usuario) |
| <a id="d-26"></a>D-26 | Permissões por módulo | Configurações → Equipe → membro | Proprietário, administrador e permissões de clientes, vendas, agendamentos e estoque | Confirmar diferença entre papéis fixos e permissões personalizadas, menus visíveis e alcance de dados por unidade. | [Vizum](https://vizum.app/help-center/permissoes-de-usuario) |
| <a id="d-27"></a>D-27 | Gestão multióticas | Painel por unidade ou consolidado | Unidade, vendas, estoque, equipe, financeiro e comparativos | O número de unidades depende do plano. Transferências de estoque entre lojas e seu formulário seguem a confirmar. | [Vizum](https://vizum.app/landing/features/multi-store) |
| <a id="d-28"></a>D-28 | Assistente de IA | Assistente IA | Pergunta em texto, contexto, respostas e relatório sugerido | Oferta descreve consultas de vendas, estoque, clientes e produção. Conferir recorte de unidade, cotas e ações disponíveis. | [Vizum](https://vizum.app/landing/features/ai-assistant) |
| <a id="d-29"></a>D-29 | WhatsApp e modelos de aviso | Integração WhatsApp | Texto, destinatários pretendidos, momento de envio, modelo e evento | Modelos de consulta e pedido pronto, lembretes, feedback e consulta da própria loja via IA são anunciados. Testar evento e prévia antes de qualquer envio externo. | [Vizum](https://vizum.app/landing/features/whatsapp) |
| <a id="d-30"></a>D-30 | Lembretes financeiros e pós-venda | Lembretes ou assistente | Vencimento, data do aviso, valor, estado e lembrete de pedido/exame | A apresentação descreve criar, alterar e cancelar o lembrete, além de associar boletos e despesas ao vencimento. | [Vizum](https://vizum.app/landing/features/reminders) |
| <a id="d-31"></a>D-31 | Assinatura e plano | Configuração inicial ou assinatura | Plano e ciclo mensal/anual; limites de óticas, usuários e acesso a módulos | A oferta anuncia teste de 30 dias. Estoque, NFS-e e Kanban constam no Profissional; a API dedicada aparece no Enterprise. | [Vizum](https://vizum.app/landing/pricing) |

## Campos condicionais e validações descritas

### Venda originada de exame

Telas relacionadas [D-05](#d-05), [D-07](#d-07), [D-10](#d-10), [D-11](#d-11). [Agendar Consulta](https://vizum.app/help-center/agendar-consulta) · [Criar Venda](https://vizum.app/help-center/criar-venda).

| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |
|---|---|---|---|
| Cliente | Selecionar ou cadastrar | Exigência exata a confirmar | O guia usa cliente no agendamento e na abertura da venda. |
| Data / Horário / Tipo de exame / Observações | Data, hora e dados do agendamento | Exigência exata a confirmar | O exame passa a aparecer no calendário e na lista por situação. |
| Marca / Modelo / Cor / Valor | Dados da armação | Ao informar uma armação | A armação pode vir do estoque ou ser cadastrada durante a venda. |
| Tipo / Material / Tratamentos | Especificações de lente | Para informar a lente | O guia cita monofocal, bifocal e progressiva como tipos. |
| Esférico / Cilíndrico / Eixo / Adição | Grau da lente | A confirmar na interface | A ajuda descreve os campos no fluxo da venda e o reaproveitamento de dados da consulta vinculada. |
| Forma / Parcelamento | Seleção e número | Conforme a forma escolhida | Crédito admite parcelas. A venda pode dividir o pagamento entre formas. |

### Produção, estoque e fiscal

Telas relacionadas [D-13](#d-13), [D-16](#d-16), [D-18](#d-18), [D-22](#d-22). [Estoque](https://vizum.app/help-center/gerenciar-estoque) · [Produção](https://vizum.app/landing/features/production-control) · [Fiscal](https://vizum.app/landing/features/nfe).

| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |
|---|---|---|---|
| Aro / Ponte / Haste | Medidas da armação | A confirmar na interface | Aparecem no guia de cadastro da armação, junto de custo, preço e quantidade. |
| Etapa / Tag / Laboratório | Estado, etiqueta e filtro | Conforme módulo de produção | A apresentação mostra arraste, identificação por tag e busca por laboratório; exigir confirmação na sessão. |
| Tomador / Código do serviço / ISS / Valor líquido | Dados exibidos na NFS-e | Conforme documento e plano | Campos da ilustração fiscal do fornecedor. A edição, a obrigatoriedade e os valores efetivamente herdados ficam pendentes. |

## Funções e fluxos combinados

| Fluxo | Pré-requisito e origem | Resultado a conferir no destino | Estado do teste |
|---|---|---|---|
| Conta → organização → painel<br>[D-01](#d-01) → [D-02](#d-02) → [D-31](#d-31) | E-mail de teste verificado e configuração inicial. | Conferir nome, endereço, contatos, plano, indicadores e papel efetivo. | Documentado na ajuda. |
| Agendamento → exame → venda<br>[D-05](#d-05) → [D-07](#d-07) → [D-10](#d-10) | Cliente ou cadastro rápido e exame concluído. | Abrir venda vinculada e comparar campos herdados do exame, incluindo as especificações de lente. | Documentado na ajuda. |
| Venda → estoque → OS → produção<br>[D-10](#d-10) → [D-18](#d-18) → [D-12](#d-12) → [D-13](#d-13) → [D-15](#d-15) | Cliente, armação, lente e permissão da loja. | Comparar a quantidade antes/depois, a OS gerada e o cartão no quadro. Observar status da venda, da OS e do portal ao mover o cartão. | Documentado em ajuda e apresentação; gravação pendente. |
| Produção → pedido de lente → laboratório<br>[D-19](#d-19) → [D-13](#d-13) → [D-14](#d-14) | OS e item com fornecedor cadastrado e módulo de estoque/produção liberado. | Identificar se o pedido nasce de venda, OS ou formulário próprio; conferir campos compartilhados e status. | Pedido e filtros anunciados; o vínculo exato aguarda painel. |
| Venda → pagamento → caixa<br>[D-10](#d-10) → [D-11](#d-11) → [D-21](#d-21) | Venda com pagamento misto ou parcelado e módulo de caixa disponível. | Conferir pagamentos, vencimentos e histórico; em caso de cancelamento, conferir se há reversão. | Pagamento documentado; caixa com disponibilidade divergente nas páginas oficiais. |
| Venda → NF-e ou NFS-e<br>[D-12](#d-12) → [D-22](#d-22) → [D-23](#d-23) | Plano, credenciais de homologação e dados fiscais. | Comparar dados herdados, situação, documento de serviço/mercadoria e mensagens de validação. | Integração anunciada; emissão exige ambiente de teste. |
| Produção e agenda → avisos → portal<br>[D-13](#d-13) → [D-05](#d-05) → [D-29](#d-29) → [D-15](#d-15) | Canal de teste e modelo associados ao evento. | Verificar a prévia, os destinatários, a ativação e os dados que o portal expõe. | Documentado na apresentação; disparo a verificar. |
| Loja → equipe → relatórios<br>[D-27](#d-27) → [D-26](#d-26) → [D-24](#d-24) | Organização com segunda unidade e perfil distinto liberados. | Alternar loja e conferir escopo de vendas, estoque, agenda, permissões e relatórios. | Anunciado; depende do plano e da sessão. |

### Guias anunciados com HTTP 404

Foram encontrados 24 destinos de ajuda com HTTP 404 a partir dos links oficiais. Há seis guias operacionais publicados na central. A seção de recursos e a página comercial fornecem evidência complementar sobre parte dos módulos. A navegação correspondente no painel fica pendente.

| Área | Guias indisponíveis |
|---|---|
| Primeiros passos e clientes | [Introdução](https://vizum.app/help-center/introducao), [Solução de Problemas](https://vizum.app/help-center/solucao-de-problemas), [Cadastro](https://vizum.app/help-center/cadastro-de-clientes), [Histórico](https://vizum.app/help-center/historico-de-clientes) e [Receitas](https://vizum.app/help-center/receitas-de-clientes) |
| Vendas e agendamentos | [Pagamentos](https://vizum.app/help-center/pagamentos), [Documentos](https://vizum.app/help-center/documentos-de-venda), [Lista de Exames](https://vizum.app/help-center/lista-de-exames) e [Calendário](https://vizum.app/help-center/calendario) |
| Estoque e produção | [Armações](https://vizum.app/help-center/armacoes), [Lentes](https://vizum.app/help-center/lentes), [Pedidos de Lentes](https://vizum.app/help-center/pedidos-de-lentes), [Controle de Produção](https://vizum.app/help-center/controle-de-producao) e [Kanban](https://vizum.app/help-center/kanban) |
| Fiscal e relatórios | [Emitir Nota](https://vizum.app/help-center/emitir-nfe), [Configurações Fiscais](https://vizum.app/help-center/configuracoes-fiscais) e relatórios [Geral](https://vizum.app/help-center/relatorios-geral), [Vendas](https://vizum.app/help-center/relatorios-vendas), [Clientes](https://vizum.app/help-center/relatorios-clientes) e [Equipe](https://vizum.app/help-center/relatorios-equipe) |
| Equipe e caixa | [Membros](https://vizum.app/help-center/membros-da-equipe), [Notificações](https://vizum.app/help-center/notificacoes), [Fluxo de Caixa](https://vizum.app/help-center/fluxo-de-caixa) e [Movimentações](https://vizum.app/help-center/movimentacoes) |

## Pendências de cobertura

- **Ativação do plano** · Os testes dos planos Básico e Profissional abriram checkout Stripe. O fluxo solicitou dados de cartão e mostrou cobrança mensal após o teste. Foram conferidas as etapas até o checkout, conforme a condição de testar sem cadastrar cartão. [Profissional](#s-02) · [Básico](#s-03)
- **Demonstração pública** · O link oficial Solicitar demo respondeu HTTP 404 na conferência. O acesso operacional depende de uma demonstração ou ativação de teste que o fornecedor disponibilize sem cartão. [Caminho da demonstração](https://vizum.app/landing/request-demo)
- **Campos e efeitos operacionais** · A conferência de navegação, do vínculo entre venda e pedido de lentes, do caixa, do Kanban e dos demais registros depende do painel autenticado com teste ativo.
