# plugNmeet

## Acesso e escopo

- **Categoria** · Comunicação corporativa por videochamada.
- **Conferência** · 30/11/2026.
- **Modalidade** · Demonstração interativa. Versão estável da demonstração, com sala própria e participação como ouvinte.
- **Acesso observado** · 10 telas internas ou estados navegáveis. Demonstração estável aberta em sala própria, no modo ouvinte.
- **Perfil confirmado** · Organizador demonstrativo que entrou como ouvinte.
- **Fontes oficiais** · [Entrada](https://demo.plugnmeet.com/landing.html) · [Oferta e funções anunciadas](https://www.plugnmeet.org/) · [Roteiro ou portal oficial](https://www.plugnmeet.org/docs/intro).

## Inventário de telas

A obrigatoriedade segue os rótulos e controles exibidos. Campos de busca, seleção, navegação e leitura são registrados quando aparecem na interface.

<a id="p-01-demonstracao-formulario"></a>

### P-01 · Demonstração · formulário

**Caminho** · [Tela observada](https://demo.plugnmeet.com/login.html).

**Ações e controles visíveis** · Custom · Random · Submit · Reset.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| plugNmeet API Key | text | Indicado como obrigatório | A confirmar |
| plugNmeet API Secret | password | Indicado como obrigatório | A confirmar |
| Room | select-one | A confirmar | Opções · Room 1, Room 2, Room 3, Room 4, Room 5, Room 6, Room 7, Room 8, Room 9, Room 10, Room 11, Room 12, Room 13, Room 14, Room 15 |
| User type | select-one | A confirmar | Opções · Admin, Participant |
| Name | text | Indicado como obrigatório | A confirmar |
| User Id | text | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

<a id="p-02-identificacao-de-sala-personalizada"></a>

### P-02 · Identificação de sala personalizada

**Caminho** · [Tela observada](https://demo.plugnmeet.com/login.html).

**Ações e controles visíveis** · Random · List · Submit · Reset.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| plugNmeet API Key | text | Indicado como obrigatório | A confirmar |
| plugNmeet API Secret | password | Indicado como obrigatório | A confirmar |
| Room · Identificador personalizado | text | A confirmar | A confirmar |
| User type | select-one | A confirmar | Opções · Admin, Participant |
| Name | text | Indicado como obrigatório | A confirmar |
| User Id | text | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/P-02.png)

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| S-01 | [Pré-entrada da demonstração](#s-01-pre-entrada-da-demonstracao) | Observado na interface |
| S-02 | [Sala demonstrativa · Participação sem microfone](#s-02-sala-demonstrativa-participacao-sem-microfone) | Observado na interface |
| S-03 | [Show Chat](#s-03-show-chat) | Observado na interface |
| S-04 | [Reactions](#s-04-reactions) | Observado na interface |
| S-05 | [Show Whiteboard](#s-05-show-whiteboard) | Observado na interface |
| S-06 | [More options](#s-06-more-options) | Observado na interface |
| S-07 | [Configurações de bloqueio](#s-07-configuracoes-de-bloqueio) | Observado na interface |
| S-08 | [Manage Waiting Room](#s-08-manage-waiting-room) | Observado na interface |
| S-09 | [Manage Breakout Rooms](#s-09-manage-breakout-rooms) | Observado na interface |
| S-10 | [Play External Video](#s-10-play-external-video) | Observado na interface |

**Controles recorrentes** · Close · Connection quality · End meeting · Menu · More options · Raise Hand · Reactions · Share Screen · Show Whiteboard · Start Recording · Toggle theme · Turn On Camera · Turn On Microphone.

<a id="s-01-pre-entrada-da-demonstracao"></a>

#### S-01 · Pré-entrada da demonstração

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Ready to join?.

**Ações e controles visíveis** · Select Microphone · Select Camera · Enable Microphone and Camera · Join as a listener.

A tela apresentou conteúdo e ações. Este estado ficou sem campos editáveis ou filtros identificáveis na captura.

[Captura da tela](capturas/S-01.png)

<a id="s-02-sala-demonstrativa-participacao-sem-microfone"></a>

#### S-02 · Sala demonstrativa · Participação sem microfone

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room.

**Ações e controles visíveis** · Pick a Random Participant · Hide Participant List · Show Chat.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search for Participant | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-02.png)

<a id="s-03-show-chat"></a>

#### S-03 · Show Chat

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room.

**Ações e controles visíveis** · Show public chat in Picture-in-Picture · Sync chat with peers · To: Public Chat · Show Participant List · Hide Chat.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Send a message, paste an image, or drop a file here (New line: Shift + Enter) | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/S-03.png)

<a id="s-04-reactions"></a>

#### S-04 · Reactions

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room.

**Ações e controles visíveis** · Show public chat in Picture-in-Picture · Sync chat with peers · To: Public Chat · 👍 · ❤️ · 😂 · 🎉 · 👏 · 🙌 · 😯 · Show Participant List · Hide Chat.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Send a message, paste an image, or drop a file here (New line: Shift + Enter) | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/S-04.png)

<a id="s-05-show-whiteboard"></a>

#### S-05 · Show Whiteboard

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room.

**Ações e controles visíveis** · Show public chat in Picture-in-Picture · Sync chat with peers · To: Public Chat · Hide Whiteboard · Show Participant List · Hide Chat.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Send a message, paste an image, or drop a file here (New line: Shift + Enter) | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/S-05.png)

<a id="s-06-more-options"></a>

#### S-06 · More options

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Ações e controles visíveis** · AI Tools · Start Live Stream · Transcription & Translation · Enable polls · Play External Video · Share External Link · Enable Shared Notepad · Enable Countdown Timer · Mute Everyone · Meeting Lock Settings · Manage Waiting Room · Manage Breakout Rooms.

A tela apresentou conteúdo e ações. Este estado ficou sem campos editáveis ou filtros identificáveis na captura.

[Captura da tela](capturas/S-06.png)

<a id="s-07-configuracoes-de-bloqueio"></a>

#### S-07 · Configurações de bloqueio

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room · Meeting Lock Settings.

**Ações e controles visíveis** · Pick a Random Participant · Hide Participant List · Show Chat.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search for Participant | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-07.png)

<a id="s-08-manage-waiting-room"></a>

#### S-08 · Manage Waiting Room

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room · Manage Waiting Room.

**Ações e controles visíveis** · Pick a Random Participant · Hide Participant List · Show Chat · Update.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search for Participant | text | A confirmar | A confirmar |
| Campo sem rótulo | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/S-08.png)

<a id="s-09-manage-breakout-rooms"></a>

#### S-09 · Manage Breakout Rooms

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room · Manage Breakout Rooms.

**Ações e controles visíveis** · Pick a Random Participant · Hide Participant List · Show Chat · 1 · Random Selection · Start Breakout Rooms.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search for Participant | text | A confirmar | A confirmar |
| Duration (minutes) | number | A confirmar | A confirmar |
| Welcome Message | textarea | A confirmar | A confirmar |
| Allow participants to return to main room Participants can leave their breakout room and return to the main room on their own. | checkbox | A confirmar | Marcado inicialmente |
| Allow participants to choose their room Participants can join any breakout room themselves. | checkbox | A confirmar | A confirmar |
| Room 1 | text | A confirmar | A confirmar |
| Share current whiteboard file with breakout rooms Shares the currently open presentation with each breakout room. The shared file is the one currently | checkbox | A confirmar | A confirmar |
| Share notepad with breakout rooms Shares the current shared notepad with each breakout room. | checkbox | A confirmar | A confirmar |
| Share polls with breakout rooms 0 polls will be shared with each breakout room. | checkbox | A confirmar | Desabilitado |

[Captura da tela](capturas/S-09.png)

<a id="s-10-play-external-video"></a>

#### S-10 · Play External Video

**Destino** · [Abrir o serviço](https://demo.plugnmeet.com/landing.html) · Estado observado na sessão de teste.

**Seções visíveis** · Demo room · Play External Video.

**Ações e controles visíveis** · Pick a Random Participant · Hide Participant List · Show Chat · From a Link · Upload a File · Play.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Search for Participant | text | A confirmar | A confirmar |
| Video URL | text | A confirmar | A confirmar |

[Captura da tela](capturas/S-10.png)

## Funções e fluxos combinados

**Fluxo investigado** · Sala de demonstração → identificação e função → preferências de dispositivo → sala e painéis de colaboração.

**Procedimento e verificações** · Compare os campos de sala, tipo de usuário e pré-entrada com participantes, chat, quadro branco e menus de colaboração.

**Resultado** · As telas e os campos confirmados constam no inventário. As etapas dependentes de perfis, dados ou ações posteriores estão nas pendências.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Login demo → pré-entrada | ID da sala, tipo de usuário e nome | Identificar os parâmetros exibidos pelo formulário da demonstração. | Verificações conforme os estados observados e as pendências. |
| Pré-entrada → reunião | Modo ouvinte e dispositivos | Conferir os controles para participar com mídia desativada. | Verificações conforme os estados observados e as pendências. |
| Sala → colaboração | Painéis e menus disponíveis | Mapear controles de chat, participantes, reações e quadro branco. | Verificações conforme os estados observados e as pendências. |

## Pendências de cobertura

- A observação foi feita na sala de teste. A interação entre participantes e as ações de gravação, envio e compartilhamento precisam de cenário próprio.
- A lista de telas pode variar com a versão e a configuração feita pelo administrador da instância.
- Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.
