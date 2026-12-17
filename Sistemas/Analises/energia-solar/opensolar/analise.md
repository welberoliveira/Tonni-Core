# OpenSolar

## Acesso e escopo

- **Categoria** · Energia solar.
- **Conferência** · 27/11/2026.
- **Modalidade** · Plano gratuito · Software principal gratuito, com opção de verificação por e-mail..
- **Acesso observado** · A primeira tentativa chegou ao envio das credenciais. A interface permaneceu em criação da conta. O login e a nova tentativa não liberaram o painel, e a etapa de verificação por e-mail não ficou disponível.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://app.opensolar.com/register) · [Verificação da conta por e-mail](https://support.opensolar.com/hc/en-us/articles/14092301759375-Verifying-your-OpenSolar-Account).

## Inventário de telas

### P-01 · OpenSolar \| Free Solar Software to Design, Sell & Manage Projects

**Caminho** · [Abrir entrada oficial](https://app.opensolar.com/register).

**Ações e controles visíveis** · Continuar · Já tem uma conta? Iniciar sessão.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| locale | text | A confirmar | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### P-02 · Informações da empresa

**Ações e controles visíveis** · 1 Introduzir as informações da sua empresa · 2 Configurar as suas credenciais · 3 Adicionar membros de equipa · 4 Verificar a sua empresa · Já tem uma conta? Iniciar sessão · Continuar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| locale | text | A confirmar | A confirmar |
| Nome da empresa * | text | Indicado como obrigatório | A confirmar |
| E-mail da empresa * | email | Indicado como obrigatório | A confirmar |
| org_registration.country_iso2 | text | A confirmar | A confirmar |
| org_registration.sales_phone_number_metadata.custom_data.os_meta.phone_country_iso2 | text | A confirmar | A confirmar |
| Número de telefone empresarial | text | A confirmar | A confirmar |
| Sítio Web | text | A confirmar | A confirmar |
| Código Postal | text | A confirmar | A confirmar |
| org_registration.service_offering | text | Indicado como obrigatório | A confirmar |
| org_registration.projects_sold_per_month | text | A confirmar | A confirmar |

[Captura da tela](capturas/etapa-empresa.png)

### P-03 · Credenciais pessoais

**Ações e controles visíveis** · Introduzir as informações da sua empresa · 2 Configurar as suas credenciais · 3 Adicionar membros de equipa · 4 Verificar a sua empresa · Já tem uma conta? Iniciar sessão · Mostrar palavra-passe · Criar conta.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| locale | text | A confirmar | A confirmar |
| Nome próprio * | text | Indicado como obrigatório | A confirmar |
| Apelido | text | A confirmar | A confirmar |
| E-mail * | email | Indicado como obrigatório | A confirmar |
| Palavra-passe * | password | Indicado como obrigatório | A confirmar |
| org_registration.phone_metadata.custom_data.os_meta.phone_country_iso2 | text | A confirmar | A confirmar |
| O seu número de telefone | text | A confirmar | A confirmar |
| org_registration.gdpr_email_consent | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/etapa-acesso.png)

### P-04 · Verificação do cadastro

**Ações e controles visíveis** · Introduzir as informações da sua empresa · 2 Configurar as suas credenciais · 3 Adicionar membros de equipa · 4 Verificar a sua empresa · Já tem uma conta? Iniciar sessão · Mostrar palavra-passe · A criar conta....

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| locale | text | A confirmar | A confirmar |
| Nome próprio * | text | Indicado como obrigatório | A confirmar |
| Apelido | text | A confirmar | A confirmar |
| E-mail * | email | Indicado como obrigatório | A confirmar |
| Palavra-passe * | password | Indicado como obrigatório | A confirmar |
| org_registration.phone_metadata.custom_data.os_meta.phone_country_iso2 | text | A confirmar | A confirmar |
| O seu número de telefone | text | A confirmar | A confirmar |
| org_registration.gdpr_email_consent | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/etapa-verificacao.png)

### Interfaces internas

**Bloqueado.** A primeira tentativa chegou ao envio das credenciais. A interface permaneceu em criação da conta. O login e a nova tentativa não liberaram o painel, e a etapa de verificação por e-mail não ficou disponível.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

O fornecedor oferece software principal gratuito com CRM, projeto fotovoltaico e propostas. A central de ajuda permite verificação comercial por e-mail.

**Fluxo investigado** · Cadastro do cliente → dimensionamento → proposta → gestão do projeto.

**Procedimento e verificações** · Com cliente de exemplo, compare dados de local e dimensionamento entre projeto, proposta e gestão. Pare na prévia de qualquer envio ao cliente.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente e local → desenho do sistema | Conta verificada, projeto e endereço de exemplo | Confira o vínculo entre o projeto, a área de instalação e a configuração de equipamentos. | Fluxo pendente de acesso. |
| Desenho → proposta → acompanhamento | Desenho completo e dados de preço | Compare os dados no orçamento e os estados da proposta depois de gerar uma prévia. | Fluxo pendente de acesso. |

## Pendências de cobertura

- A primeira tentativa chegou ao envio das credenciais. A interface permaneceu em criação da conta. O login e a nova tentativa não liberaram o painel, e a etapa de verificação por e-mail não ficou disponível.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
