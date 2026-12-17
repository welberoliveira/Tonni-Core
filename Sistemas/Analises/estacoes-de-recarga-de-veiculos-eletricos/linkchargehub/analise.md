# LinkChargeHub

## Acesso e escopo

- **Categoria** · Estações de recarga de veículos elétricos.
- **Conferência** · 30/11/2026.
- **Modalidade** · Demonstração em leitura. Instância CSMS com credenciais de demonstração preenchidas pelo fornecedor.
- **Acesso observado** · 30 telas internas ou estados navegáveis. CSMS de leitura, com monitoramento e menus administrativos.
- **Perfil confirmado** · Perfil guest da instância demonstrativa.
- **Fontes oficiais** · [Entrada](https://demo.linkchargehub.com/) · [Oferta e funções anunciadas](https://linkchargehub.com/en/demo/).

## Inventário de telas

A obrigatoriedade segue os rótulos e controles exibidos. Campos de busca, seleção, navegação e leitura são registrados quando aparecem na interface.

<a id="p-01-login-publico-da-demonstracao"></a>

### P-01 · Login público da demonstração

**Caminho** · [Tela observada](https://demo.linkchargehub.com/#/login?redirect=%2Findex).

**Ações e controles visíveis** · Log In.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Username | text | A confirmar | A confirmar |
| Password | password | A confirmar | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| S-01 | [Painel demonstrativo](#s-01-painel-demonstrativo) | Observado na interface |
| S-02 | [Site Monitoring](#s-02-site-monitoring) | Observado na interface |
| S-03 | [Charging Orders](#s-03-charging-orders) | Observado na interface |
| S-04 | [Coupon List](#s-04-coupon-list) | Observado na interface |
| S-05 | [Issue Records](#s-05-issue-records) | Observado na interface |
| S-06 | [User Groups](#s-06-user-groups) | Observado na interface |
| S-07 | [Users · User Management](#s-07-users-user-management) | Observado na interface |
| S-08 | [Charging Cards](#s-08-charging-cards) | Observado na interface |
| S-09 | [Withdrawal Requests](#s-09-withdrawal-requests) | Observado na interface |
| S-10 | [Models](#s-10-models) | Observado na interface |
| S-11 | [Stations](#s-11-stations) | Observado na interface |
| S-12 | [Chargers](#s-12-chargers) | Observado na interface |
| S-13 | [Connectors](#s-13-connectors) | Observado na interface |
| S-14 | [Messages](#s-14-messages) | Observado na interface |
| S-15 | [App Versions](#s-15-app-versions) | Observado na interface |
| S-16 | [Feedback](#s-16-feedback) | Observado na interface |
| S-17 | [Operation Settings](#s-17-operation-settings) | Observado na interface |
| S-18 | [Platform Guide](#s-18-platform-guide) | Observado na interface |
| S-19 | [Device Integration Guide](#s-19-device-integration-guide) | Observado na interface |
| S-20 | [Charging Transactions](#s-20-charging-transactions) | Observado na interface |
| S-21 | [Search Charging Records](#s-21-search-charging-records) | Observado na interface |
| S-22 | [Top-up Orders](#s-22-top-up-orders) | Observado na interface |
| S-23 | [Transaction Details](#s-23-transaction-details) | Observado na interface |
| S-24 | [Operating Revenue](#s-24-operating-revenue) | Observado na interface |
| S-25 | [Financial Overview](#s-25-financial-overview) | Observado na interface |
| S-26 | [Station Statistics](#s-26-station-statistics) | Observado na interface |
| S-27 | [Users · System](#s-27-users-system) | Observado na interface |
| S-28 | [Roles](#s-28-roles) | Observado na interface |
| S-29 | [Menus](#s-29-menus) | Observado na interface |
| S-30 | [Dictionaries](#s-30-dictionaries) | Observado na interface |

**Controles recorrentes** · guest · Reset · Search.

<a id="s-01-painel-demonstrativo"></a>

#### S-01 · Painel demonstrativo

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/index).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Query · Today · Yesterday · Last 7 Days · Last 30 Days · This Month · Last Month · Last 12 Months · LinkCharge · Home · Site Monitoring.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |

[Captura da tela](capturas/S-01.png)

<a id="s-02-site-monitoring"></a>

#### S-02 · Site Monitoring

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/monitor2).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · LIVE · Refresh Now · Dark mode · Fullscreen · LinkCharge · Home · Site Monitoring.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search pile name / code | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| All Stations | text | A confirmar | Somente leitura |

[Captura da tela](capturas/S-02.png)

<a id="s-03-charging-orders"></a>

#### S-03 · Charging Orders

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/Orders/order).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Delete · Operation · LinkCharge · Home · Site Monitoring · Charging Orders.

**Colunas visíveis** · Order No / Nickname · Station / Pile Code · Plate Number · Charge Duration · Charge KWh · Order Status · Abnormal · Currency · Order Amount · Paid Amount · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter order number | text | A confirmar | A confirmar |
| Please select order status | text | A confirmar | Somente leitura |
| Please select | text | A confirmar | Somente leitura |
| Please enter user name | text | A confirmar | A confirmar |
| Please enter pile number | text | A confirmar | A confirmar |
| Please enter gun number | text | A confirmar | A confirmar |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-03.png)

<a id="s-04-coupon-list"></a>

#### S-04 · Coupon List

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/coupon/coupon).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Delete · Edit · Grant · LinkCharge · Home · Site Monitoring · Coupon List · Issue Records.

**Colunas visíveis** · Coupon Name · Type · Discount · Threshold · Scope · Claim Period · Validity · Issued/Total · Claim Scenes · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Enter coupon name | text | A confirmar | A confirmar |
| Coupon Type | text | A confirmar | Somente leitura |
| Select status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-04.png)

<a id="s-05-issue-records"></a>

#### S-05 · Issue Records

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/coupon/userCoupon).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · LinkCharge · Home · Site Monitoring · Coupon List · Issue Records.

**Colunas visíveis** · User · Coupon Name · Type · Actual Discount · Validity · Status · Source · Claim Time · Use Time · Order No..

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nickname/Email/User ID | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Select status | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 2 |

[Captura da tela](capturas/S-05.png)

<a id="s-06-user-groups"></a>

#### S-06 · User Groups

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/userManager/appusergroup).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Operation · LinkCharge · Home · Site Monitoring · User Groups · Users · Charging Cards · Withdrawal Requests.

**Colunas visíveis** · ID · Group Name · Free Charging · Discount Percent · Manage Permission · User Count · Status · Create Time · Update Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter group name | text | A confirmar | A confirmar |
| Please select status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-06.png)

<a id="s-07-users-user-management"></a>

#### S-07 · Users · User Management

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/userManager/appuser).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Balance Flow · Recharge · Disable Account · LinkCharge · Home · Site Monitoring · User Groups · Users · Charging Cards · Withdrawal Requests.

**Colunas visíveis** · User ID · Username · Nickname · Hobbies · Email · Gender · Cars · Balance · Account Status · Last Login · Register Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Enter username | text | A confirmar | A confirmar |
| Enter nickname | text | A confirmar | A confirmar |
| Enter email | text | A confirmar | A confirmar |
| Select gender | text | A confirmar | Somente leitura |
| Select account status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 4 |

[Captura da tela](capturas/S-07.png)

<a id="s-08-charging-cards"></a>

#### S-08 · Charging Cards

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/userManager/card).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Recharge · Delete · Import · Export · Operation · LinkCharge · Home · Site Monitoring · User Groups · Users · Charging Cards · Withdrawal Requests.

**Colunas visíveis** · Card No. · Balance · Total Recharge · Total Consume · Currency · Status · Create Time · Remark · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Enter card no. | text | A confirmar | A confirmar |
| Card status | text | A confirmar | Somente leitura |
| PHP | switch | A confirmar | Marcado inicialmente |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-08.png)

<a id="s-09-withdrawal-requests"></a>

#### S-09 · Withdrawal Requests

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/userManager/withdrawal).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Approve · Reject · LinkCharge · Home · Site Monitoring · User Groups · Users · Charging Cards · Withdrawal Requests.

**Colunas visíveis** · Application No. · User · Withdrawal Amount · Payee Method · Payee Account · Status · Applied At · Audit Info · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Application no. / user / payee account | text | A confirmar | A confirmar |
| Select status | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-09.png)

<a id="s-10-models"></a>

#### S-10 · Models

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/charging1/pileModel).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · LinkCharge · Home · Site Monitoring · Models · Stations · Chargers · Connectors.

**Colunas visíveis** · Model Name · Model Code · Protocol · Current Type · Max Power(kW) · Pile Type · Status · Update Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter model name | text | A confirmar | A confirmar |
| Please enter model code | text | A confirmar | A confirmar |
| Please select status | text | A confirmar | Somente leitura |

[Captura da tela](capturas/S-10.png)

<a id="s-11-stations"></a>

#### S-11 · Stations

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/charging1/station).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Export · Operation · LinkCharge · Home · Site Monitoring · Models · Stations · Chargers · Connectors.

**Colunas visíveis** · Station Name · Station Code · Contact Phone · Pile Count · Max Power(KW) · Business Hours · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter station name | text | A confirmar | A confirmar |
| Please enter station code | text | A confirmar | A confirmar |
| Station Status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-11.png)

<a id="s-12-chargers"></a>

#### S-12 · Chargers

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/charging1/pile).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Export · 0 · 2 · 5 · Operation · LinkCharge · Home · Site Monitoring · Models · Stations · Chargers · Connectors.

**Colunas visíveis** · Charger · Station · Pile Model · Params · Protocol · Gun Count · Run Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter pile name | text | A confirmar | A confirmar |
| Please enter pile code | text | A confirmar | A confirmar |
| Please select station | text | A confirmar | Somente leitura |
| Current Type | text | A confirmar | Somente leitura |
| Please select pile type | text | A confirmar | Somente leitura |
| Pile Status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-12.png)

<a id="s-13-connectors"></a>

#### S-13 · Connectors

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/charging1/gun).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Export · Operation · LinkCharge · Home · Site Monitoring · Models · Stations · Chargers · Connectors.

**Colunas visíveis** · Gun Code · Gun No · Current Type · Connector Type · Pile · Station · Max Power(kW) · Max Current(A) · Run Status · Total Charge Count · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please select pile | text | A confirmar | Somente leitura |
| Please select station | text | A confirmar | Somente leitura |
| Please enter gun code | text | A confirmar | A confirmar |
| Please select current type | text | A confirmar | Somente leitura |
| Gun Status | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 4 |

[Captura da tela](capturas/S-13.png)

<a id="s-14-messages"></a>

#### S-14 · Messages

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/platform/message).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · LinkCharge · Home · Site Monitoring · Messages · App Versions · Feedback · Operation Settings.

**Colunas visíveis** · Cover Image · Title · Message Type · Publish Status · View Count · Publish Time · Create Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter title | text | A confirmar | A confirmar |
| Please select message type | text | A confirmar | Somente leitura |
| Please select publish status | text | A confirmar | Somente leitura |
| Please select language | text | A confirmar | Somente leitura |

[Captura da tela](capturas/S-14.png)

<a id="s-15-app-versions"></a>

#### S-15 · App Versions

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/platform/appversion).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Edit · LinkCharge · Home · Site Monitoring · Messages · App Versions · Feedback · Operation Settings.

**Colunas visíveis** · Name · Version · Type · Status · Create Time · Update Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-15.png)

<a id="s-16-feedback"></a>

#### S-16 · Feedback

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/platform/feedback).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · LinkCharge · Home · Site Monitoring · Messages · App Versions · Feedback · Operation Settings.

**Colunas visíveis** · ID · Type · Content · Contact · Create Time · Handle Time · Handle Reply · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Select type | text | A confirmar | Somente leitura |
| Select status | text | A confirmar | Somente leitura |
| 开始日期 | text | A confirmar | A confirmar |
| 结束日期 | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-16.png)

<a id="s-17-operation-settings"></a>

#### S-17 · Operation Settings

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/platform/operatorSettings).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Save · 支付宝 · 微信支付 · PayPal · Stripe · v5Pay · 保存 · Add · LinkCharge · Home · Site Monitoring · Messages · App Versions · Feedback · Operation Settings.

**Colunas visíveis** · No. · Prepay Amount · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Campo sem rótulo | switch | A confirmar | Marcado inicialmente |
| 支付宝开放平台应用 APPID | text | A confirmar | A confirmar |
| PKCS8 格式应用私钥，用于下单签名 | textarea | A confirmar | A confirmar |
| 用于回调验签 | textarea | A confirmar | A confirmar |
| 选填，默认取系统配置 | text | A confirmar | A confirmar |
| Campo sem rótulo | text | A confirmar | Mín. 0 · Máx. 9999 |
| Enter carbon emission factor | text | A confirmar | A confirmar |
| Enter offline abnormal duration | text | A confirmar | A confirmar |
| Enter tax per kWh, e.g. 0.13 | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-17.png)

<a id="s-18-platform-guide"></a>

#### S-18 · Platform Guide

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/guid/guidePlaform).

**Seções visíveis** · LinkCharge · Charge Operating Console — Usage Guide · 1. Quick start — Bring up a charging station in 5 steps · Prepare basics and payment settings · Create a charging station · Create a charger (pile) · Create guns and generate QR codes · Verify and go live · 2. Device management · 3. Station monitoring · 4. Order management · 5. Reports · 6. User management · 7. Platform settings · Frequently asked questions.

**Ações e controles visíveis** · Get started · Open page · My pile shows offline in monitoring. How do I troubleshoot? · How do I recharge or deduct balance for a user? · How do I stop a charge in progress? · Where do I configure charging prices? · How do I review a withdrawal request? · How do I release a new App version? · How do I issue or reload a batch of cards? · I cannot find the entry for a page. What should I do? · LinkCharge · Home · Site Monitoring · Platform Guide · Device Integration Guide.

A tela apresentou conteúdo e ações. Este estado ficou sem campos editáveis ou filtros identificáveis na captura.

[Captura da tela](capturas/S-18.png)

<a id="s-19-device-integration-guide"></a>

#### S-19 · Device Integration Guide

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/guid/guideOcpp).

**Seções visíveis** · LinkCharge · OCPP Device Integration Guide · 1. Quick start in 4 steps · 2. Connection parameters · 3. OCPP JSON frame format · Example: OCPP 1.6 BootNotification (Device → Platform) · Platform response · 4. OCPP 1.6 — supported messages · 5. OCPP 2.0.1 — supported messages · 6. Typical sequences · Device boot sequence · A full charge (OCPP 1.6) · A full charge (OCPP 2.0.1) · 7. Platform implementation notes · Platform implementation notes (for firmware engineers) · 8. Troubleshooting · 9. Official specs & references.

**Ações e controles visíveis** · OCPP 1.6 spec · OCPP 2.0.1 spec · Quick start · Connection closes right after open, BootNotification returns Rejected · Charger cannot open the WebSocket (handshake failure / 404) · Connection works but drops every ~30–60 seconds · Remote stop command sent from the platform has no effect · Prepaid stop triggers too early or too late · LinkCharge · Home · Site Monitoring · Platform Guide · Device Integration Guide · OCPP 2.0.1 JSON Schema (GitHub) https://github.com/OpenChargeAlliance/OCPP-2.0.1 · WebSocket RFC 6455 https://datatracker.ietf.org/doc/html/rfc6455.

**Colunas visíveis** · Item · Value · Description / Type · Frame · Direction · Description / Action · Direction · Usage.

A tela apresentou conteúdo e ações. Este estado ficou sem campos editáveis ou filtros identificáveis na captura.

[Captura da tela](capturas/S-19.png)

<a id="s-20-charging-transactions"></a>

#### S-20 · Charging Transactions

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/transaction).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · View Detail · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · ID · Order No · Username · Email · Station · Pile Code · Gun Code · Plate Number · Electric Price · Charge(kWh) · Prepay Amount · Charging Fee · Tax · Service Fee · Total Amount · Carbon Savings(LB) · Charge Duration · Current · Voltage · SoC(%) · Start Time · End Time · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Order No, Username, Email | text | A confirmar | A confirmar |
| Select Station | text | A confirmar | Somente leitura |
| Select Pile | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-20.png)

<a id="s-21-search-charging-records"></a>

#### S-21 · Search Charging Records

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/charging).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · ID · Order No · Username · Email · Station · Pile Code · Gun Code · Plate Number · Charge(kWh) · Charging Fee · Tax · Service Fee · Total Amount · Discount Amount · Pay Amount · Carbon Savings(LB) · Charge Duration · Current · Voltage · Start Time · End Time · Status.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Order No, Username, Email | text | A confirmar | A confirmar |
| Select Station | text | A confirmar | Somente leitura |
| Select Pile | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-21.png)

<a id="s-22-top-up-orders"></a>

#### S-22 · Top-up Orders

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/recharge).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · ID · Recharge No · Username · Email · Recharge Amount · Currency · Status · Pay Time · Create Time.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Recharge No, Username, Email | text | A confirmar | A confirmar |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-22.png)

<a id="s-23-transaction-details"></a>

#### S-23 · Transaction Details

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/transactionRecord).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · ID · Order No · Username · Email · Charging Fee · Order Status · Create Time · Refund Time.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Order No, Username, Email | text | A confirmar | A confirmar |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-23.png)

<a id="s-24-operating-revenue"></a>

#### S-24 · Operating Revenue

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/operatorRevenue).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · ID · Order No · Currency · Total Revenue · Charging Fee · Service Fee · Create Time.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Enter Order No | text | A confirmar | A confirmar |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 3 |

[Captura da tela](capturas/S-24.png)

<a id="s-25-financial-overview"></a>

#### S-25 · Financial Overview

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/everyday).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · View Orders · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · Date · Total Revenue · Actual Revenue · Charging Fee · Service Fee · Discount Amount · Tax · Charge Quantity(kWh) · Charging Duration · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Last 7 Days | radio | A confirmar | Marcado inicialmente |
| Last 30 Days | radio | A confirmar | A confirmar |
| Last Month | radio | A confirmar | A confirmar |
| Order No, Username, Email | text | A confirmar | A confirmar |
| Select Station | text | A confirmar | Somente leitura |
| Select Pile | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-25.png)

<a id="s-26-station-statistics"></a>

#### S-26 · Station Statistics

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/report/stationstats).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Export · LinkCharge · Home · Site Monitoring · Charging Transactions · Search Charging Records · Top-up Orders · Transaction Details · Operating Revenue · Financial Overview · Station Statistics.

**Colunas visíveis** · Month · Station Name · Gun Count · Charge Quantity(kWh) · Total Revenue · Actual Revenue · Actual Charging Fee · Service Fee · Tax.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Select Year | text | A confirmar | A confirmar |
| Select Station | text | A confirmar | Somente leitura |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-26.png)

<a id="s-27-users-system"></a>

#### S-27 · Users · System

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/system/user).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Import · Export · LinkCharge · Home · Site Monitoring · Users · Roles · Menus · Dictionaries.

**Colunas visíveis** · User ID · Username · Nickname · Phone Number · Status · Created Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter username | text | A confirmar | A confirmar |
| Please enter phone number | text | A confirmar | A confirmar |
| User Status | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-27.png)

<a id="s-28-roles"></a>

#### S-28 · Roles

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/system/role).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Export · More · LinkCharge · Home · Site Monitoring · Users · Roles · Menus · Dictionaries.

**Colunas visíveis** · Role ID · Role Name · Role Key · Display Order · Status · Created Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter role name | text | A confirmar | A confirmar |
| Please enter role key | text | A confirmar | A confirmar |
| Role Status | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| 0 | switch | A confirmar | Marcado inicialmente |
| 1 | switch | A confirmar | Marcado inicialmente |
| 2 | switch | A confirmar | Marcado inicialmente |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 1 |

[Captura da tela](capturas/S-28.png)

<a id="s-29-menus"></a>

#### S-29 · Menus

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/system/menu).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Save Sort · Expand/Collapse · Edit · Delete · LinkCharge · Home · Site Monitoring · Users · Roles · Menus · Dictionaries.

**Colunas visíveis** · Menu Name · Type · Sort · Permission · Component · Status · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter menu name | text | A confirmar | A confirmar |
| Menu Status | text | A confirmar | Somente leitura |
| Menu | text | A confirmar | Mín. 0 · Máx. Infinity |
| Directory | text | A confirmar | Mín. 0 · Máx. Infinity |
| Button | text | A confirmar | Mín. 0 · Máx. Infinity |

[Captura da tela](capturas/S-29.png)

<a id="s-30-dictionaries"></a>

#### S-30 · Dictionaries

**Destino** · [Tela observada](https://demo.linkchargehub.com/#/system/dict).

**Seções visíveis** · LinkCharge.

**Ações e controles visíveis** · Add · Edit · Delete · Export · Refresh Cache · List · LinkCharge · Home · Site Monitoring · Users · Roles · Menus · Dictionaries.

**Colunas visíveis** · Dict ID · Dict Name · Dict Type · Status · Create Time · Operation.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Please enter dict name | text | A confirmar | A confirmar |
| Please enter dict type | text | A confirmar | A confirmar |
| Dict Status | text | A confirmar | Somente leitura |
| Start Date | text | A confirmar | A confirmar |
| End Date | text | A confirmar | A confirmar |
| Select | text | A confirmar | Somente leitura |
| Campo sem rótulo | number | A confirmar | Mín. 1 · Máx. 4 |

[Captura da tela](capturas/S-30.png)

## Funções e fluxos combinados

**Fluxo investigado** · Estação → carregador → conector → pedido de recarga → relatório.

**Procedimento e verificações** · Compare os filtros do monitoramento e os cadastros da hierarquia da estação. Relacione-os às listagens de pedidos e relatórios do perfil disponível.

**Resultado** · As telas e os campos confirmados constam no inventário. As etapas dependentes de perfis, dados ou ações posteriores estão nas pendências.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Estação → equipamento | Estação, modelo e tipo de conector | Localizar os identificadores e filtros associados à hierarquia operacional. | Verificações conforme os estados observados e as pendências. |
| Pedido → indicadores | Intervalo de datas e recarga registrada | Comparar os critérios das listagens de pedidos e dos relatórios. | Verificações conforme os estados observados e as pendências. |
| Usuários → cobrança | Grupo, cartão ou transação | Localizar os módulos de relacionamento e cobrança liberados à demonstração. | Verificações conforme os estados observados e as pendências. |

## Pendências de cobertura

- O perfil de demonstração é compartilhado e somente leitura. A conexão de um equipamento, as operações OCPP e as alterações de cadastro dependem de instância de teste própria.
- Listagens e ações dependem dos registros que a demonstração disponibiliza no momento da consulta.
- Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.
