# SysField

## Acesso e escopo

- **Categoria** · Dedetização.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 30 dias para contas criadas até 31/12/2026..
- **Acesso observado** · O cadastro por e-mail chegou à seleção de plano. O último formulário inclui um desafio antirobô que precisa ser concluído pelo titular.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://app.sysfield.com.br/acesso.html) · [Oferta e funções anunciadas](https://sysfield.com.br/planos).

## Inventário de telas

### P-01 · Criar conta · SysField

**Caminho** · [Abrir entrada oficial](https://app.sysfield.com.br/acesso.html).

**Seções visíveis** · Sua dedetizadora organizada, do agendamento ao certificado. · Comece seu teste grátis.

**Ações e controles visíveis** · Continuar com o Google.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/entrada-publica.png)

### P-02 · Cadastro alternativo por e-mail

“Prefiro usar meu e-mail” abre a etapa Você. A senha pede maiúscula, minúscula e símbolo.

**Seções visíveis** · Sua dedetizadora organizada, do agendamento ao certificado. · Comece seu teste grátis.

**Ações e controles visíveis** · Continuar com o Google · Mostrar · Continuar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Seu nome * | text | Indicado como obrigatório | A confirmar |
| WhatsApp * | text | Indicado como obrigatório | A confirmar |
| E-mail de acesso * | email | Indicado como obrigatório | A confirmar |
| Crie uma senha * | password | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/etapa-email.png)

### P-03 · Empresa

**Seções visíveis** · Sua dedetizadora organizada, do agendamento ao certificado. · Qual é a sua empresa?.

**Ações e controles visíveis** · Continuar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| CNPJ da empresa (opcional) | text | A confirmar | Exemplo no campo 00.000.000/0000-00 · Limite indicado de 18 caracteres |

[Captura da tela](capturas/etapa-empresa.png)

### P-04 · Continuação do cadastro

**Seções visíveis** · Sua dedetizadora organizada, do agendamento ao certificado. · Escolha o plano do teste.

**Ações e controles visíveis** · Criar conta grátis.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| SoloSó você: agenda, OS, certificado e financeiroR$ 69,90/mês | radio | A confirmar | A confirmar |
| StartEquipe pequena, app do técnico e contratosR$ 169,90/mês | radio | A confirmar | A confirmar |
| Pro mais completoTudo do Start + rotas, MIP e depósitosR$ 249,90/mês | radio | A confirmar | A confirmar |
| Para confirmar que você não é um robô: quanto é 2 + 2? * | text | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/etapa-plano.png)

### Interfaces internas

**Bloqueado.** O cadastro por e-mail chegou à seleção de plano. O último formulário inclui um desafio antirobô que precisa ser concluído pelo titular.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

A oferta descreve agenda, aplicativo do técnico, ordens, certificados, rotas e estoque.

**Fluxo investigado** · Agendamento → ordem de serviço → certificado.

**Procedimento e verificações** · Agende visita fictícia e compare OS e agenda. Nos perfis disponíveis, conclua um serviço de exemplo e verifique a prévia de certificado e o vínculo com o histórico do cliente.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → agenda → OS | Cliente e técnico registrados | Confira se criar o agendamento abre uma ordem e se a ordem fica disponível na rota do técnico. | Anunciado pelo fornecedor. |
| Execução → certificado → retorno | Ordem liberada e serviço de controle de pragas registrado | Verifique fotos, assinatura e emissão da prévia do certificado. Confira a data de retorno no contrato ou na agenda. | Anunciado pelo fornecedor. |

## Pendências de cobertura

- O cadastro por e-mail chegou à seleção de plano. O último formulário inclui um desafio antirobô que precisa ser concluído pelo titular.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
