# Apostol CSMS (ChargeMeCar)

## Acesso e escopo

- **Categoria** · Estações de recarga de veículos elétricos.
- **Conferência** · 30/11/2026.
- **Modalidade** · Demonstração interativa. Instância ChargeMeCar Sandbox do fornecedor.
- **Acesso observado** · 7 telas internas ou estados navegáveis. Perfil de motorista acessado. A entrada de operador foi recusada.
- **Perfil confirmado** · Motorista de demonstração.
- **Fontes oficiais** · [Entrada](https://cloud.chargemecar.com/en-US) · [Oferta e funções anunciadas](https://csms.apostoldevel.com/).

## Inventário de telas

A obrigatoriedade segue os rótulos e controles exibidos. Campos de busca, seleção, navegação e leitura são registrados quando aparecem na interface.

<a id="p-01-entrada-driver"></a>

### P-01 · Entrada · driver

**Caminho** · [Tela observada](https://cloud.chargemecar.com/en-US/auth/login).

**Seções visíveis** · Charging Station Management System · Sign In.

**Ações e controles visíveis** · Sign In · Sign in with Google · Forgot password? · Register.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Email | text | Indicado como obrigatório | Placeholder · you@example.com |
| Password | password | Indicado como obrigatório | Placeholder · Enter password |

[Captura da tela](capturas/entrada-publica.png)

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| S-01 | [Mapa do motorista](#s-01-mapa-do-motorista) | Observado na interface |
| S-02 | [Sessions](#s-02-sessions) | Observado na interface |
| S-03 | [Wallet](#s-03-wallet) | Observado na interface |
| S-04 | [Invoices](#s-04-invoices) | Observado na interface |
| S-05 | [Payments](#s-05-payments) | Observado na interface |
| S-06 | [Profile](#s-06-profile) | Observado na interface |
| S-07 | [Mapa · Tipo de conector](#s-07-mapa-tipo-de-conector) | Observado na interface |

<a id="s-01-mapa-do-motorista"></a>

#### S-01 · Mapa do motorista

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/dashboard).

**Ações e controles visíveis** · My Location.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |
| Disponibilidade | combobox | A confirmar | Opções · All, Available, Occupied |
| Tipo de conector | combobox | A confirmar | Somente leitura |

[Captura da tela](capturas/S-01.png)

<a id="s-02-sessions"></a>

#### S-02 · Sessions

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/sessions).

**Seções visíveis** · Sessions.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-02.png)

<a id="s-03-wallet"></a>

#### S-03 · Wallet

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/wallet).

**Seções visíveis** · Wallet.

**Ações e controles visíveis** · Top up · Add Card.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-03.png)

<a id="s-04-invoices"></a>

#### S-04 · Invoices

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/invoices).

**Seções visíveis** · Invoices.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-04.png)

<a id="s-05-payments"></a>

#### S-05 · Payments

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/payments).

**Seções visíveis** · Payments.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-05.png)

<a id="s-06-profile"></a>

#### S-06 · Profile

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/settings/profile).

**Seções visíveis** · driver.

**Ações e controles visíveis** · Save · Delete my profile.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |
| Login | text | A confirmar | Somente leitura |
| First Name | text | A confirmar | A confirmar |
| Last Name | text | A confirmar | A confirmar |
| Email | email | A confirmar | Somente leitura |
| Middle Name | text | A confirmar | A confirmar |
| Phone | text | A confirmar | Placeholder · +79001234567 |
| Current Password | password | Indicado como obrigatório | A confirmar |
| New Password | password | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/S-06.png)

<a id="s-07-mapa-tipo-de-conector"></a>

#### S-07 · Mapa · Tipo de conector

**Destino** · [Tela observada](https://cloud.chargemecar.com/en-US/dashboard).

**Ações e controles visíveis** · My Location.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search stations, clients... | text | A confirmar | A confirmar |
| Disponibilidade | combobox | A confirmar | Opções · All, Available, Occupied |
| Tipo de conector | combobox | A confirmar | A confirmar |

[Captura da tela](capturas/S-07.png)

## Funções e fluxos combinados

**Fluxo investigado** · Mapa → filtro de disponibilidade ou conector → sessões → carteira e histórico financeiro.

**Procedimento e verificações** · Compare o mapa e seus filtros com as áreas de sessões, carteira, faturas e pagamentos. Relacione os campos do perfil aos dados de acesso.

**Resultado** · As telas e os campos confirmados constam no inventário. As etapas dependentes de perfis, dados ou ações posteriores estão nas pendências.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Mapa → conector | Disponibilidade e tipo de conector | Identificar os controles de busca e seleção exibidos no mapa. | Verificações conforme os estados observados e as pendências. |
| Sessão → registros | Conta demonstrativa de motorista | Conferir as áreas de histórico, faturas e pagamentos. | Verificações conforme os estados observados e as pendências. |
| Carteira → recarga | Saldo da carteira | Identificar os controles de pagamento e o formulário demonstrativo quando exposto. | Verificações conforme os estados observados e as pendências. |

## Pendências de cobertura

- A credencial pública anunciada para operador foi recusada. Os módulos administrativos do operador ficaram pendentes.
- A conta demonstrativa de motorista permitiu consultar a interface. Cobranças, recargas físicas, pagamentos e alterações do perfil precisam de validação em ambiente próprio.
- Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.
