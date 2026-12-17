# Atende O.S.

## Acesso e escopo

- **Categoria** · Segurança eletrônica.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 14 dias sem cartão. Plano grátis posterior, com limites..
- **Acesso observado** · Painel acessado. O inventário identifica os destinos observados e os limites exibidos pela oferta disponível.
- **Prazo observado** · 14 dias restantes no painel.
- **Perfil confirmado** · Perfil padrão da conta de avaliação.
- **Fontes oficiais** · [Entrada](https://atendeos.com.br/cadastro) · [Oferta e funções anunciadas](https://atendeos.com.br/seguranca-eletronica).

## Inventário de telas

### P-01 · Atende O.S. — Gestão de Ordens de Serviço

**Caminho** · [Abrir entrada oficial](https://atendeos.com.br/cadastro).

**Seções visíveis** · Criar conta grátis.

**Ações e controles visíveis** · × · Empresa · Técnico · Cadastrar · Mostrar senha · Criar conta e entrar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| CNPJ * | text | Indicado como obrigatório | Exemplo no campo 00.000.000/0001-00 · Limite indicado de 18 caracteres |
| WhatsApp * | text | Indicado como obrigatório | Limite indicado de 15 caracteres |
| Nome da Empresa * | text | Indicado como obrigatório | Limite indicado de 150 caracteres |
| Ramo de atuação * | select-one | Indicado como obrigatório | Selecione o ramo da empresa, Ar-condicionado e refrigeração, Geradores de energia, Compressores de ar, Energia solar, Manutenção predial, Segurança eletrônica, Elevadores, Outro ramo de manutenção |
| E-mail * | email | Indicado como obrigatório | Limite indicado de 150 caracteres |
| Mínimo 8 caracteres, com letras e números | password | A confirmar | Limite indicado de 128 caracteres |
| Repita a senha | password | A confirmar | Limite indicado de 128 caracteres |

[Captura da tela](capturas/entrada-publica.png)

### Telas internas visitadas

| ID | Tela ou caminho | Cobertura |
|---|---|---|
| AT-01 | [Painel de entrada](#at-01-painel-de-entrada) | Observado na interface |
| AT-02 | [Área de Trabalho](#at-02-area-de-trabalho) | Observado na interface |
| AT-03 | [Teste — 14 dias restantes](#at-03-teste-14-dias-restantes) | Observado na interface |
| AT-04 | [Nova O.S.](#at-04-nova-os) | Observado na interface |
| AT-05 | [Agenda](#at-05-agenda) | Observado na interface |
| AT-06 | [Planos de manutenção](#at-06-planos-de-manutencao) | Observado na interface |
| AT-07 | [Relatórios](#at-07-relatorios) | Observado na interface |
| AT-08 | [Painéis / Dashboards](#at-08-paineis-dashboards) | Observado na interface |
| AT-09 | [Empresa](#at-09-empresa) | Observado na interface |
| AT-10 | [Técnicos](#at-10-tecnicos) | Observado na interface |
| AT-11 | [Clientes](#at-11-clientes) | Observado na interface |
| AT-12 | [Equipamentos](#at-12-equipamentos) | Observado na interface |
| AT-13 | [Checklists](#at-13-checklists) | Observado na interface |
| AT-14 | [Configurações](#at-14-configuracoes) | Observado na interface |
| ATF-01 | [Formulário de novo cliente](#atf-01-formulario-de-novo-cliente) | Observado na interface |
| ATF-02 | [Formulário de novo equipamento](#atf-02-formulario-de-novo-equipamento) | Observado na interface |
| ATF-03 | [Formulário de checklist](#atf-03-formulario-de-checklist) | Observado na interface |
| ATF-04 | [Seletor de cliente na O.S.](#atf-04-seletor-de-cliente-na-os) | Observado na interface |
| ATF-05 | [Equipamento na O.S.](#atf-05-equipamento-na-os) | Bloqueado |
| ATF-06 | [Serviço na O.S.](#atf-06-servico-na-os) | Bloqueado |
| ATF-07 | [Item avulso na O.S.](#atf-07-item-avulso-na-os) | Observado na interface |

<a id="at-01-painel-de-entrada"></a>

#### AT-01 · Painel de entrada

**Destino** · [Tela observada](https://atendeos.com.br/app).

**Ações e controles visíveis** · Sair.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/AT-01.png)

<a id="at-02-area-de-trabalho"></a>

#### AT-02 · Área de Trabalho

**Destino** · [Tela observada](https://atendeos.com.br/app).

**Ações e controles visíveis** · Sair · Completar · Cadastrar · Abrir OS · + Nova O.S. · Pendente · Em Execução · Finalizada · Corretiva · Preventiva · Preditiva · Garantia · Hoje · Esta semana.

**Colunas observadas** · OS Nº, TIPO, CLIENTE, ITEM, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Controle sem rótulo | select-one | A confirmar | Data solicitação, Data agendada, Nº OS |
| Buscar cliente... | text | A confirmar | A confirmar |

[Captura da tela](capturas/AT-02.png)

<a id="at-03-teste-14-dias-restantes"></a>

#### AT-03 · Teste — 14 dias restantes

**Destino** · [Tela observada](https://atendeos.com.br/app/pagamento).

**Ações e controles visíveis** · Sair · MENSAL R$ 89,90 por mês · ANUAL · 17% OFF R$ 74,92 por mês — R$ 899,00 cobrados 1× por ano · Contratar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Técnicos adicionais | number | A confirmar | A confirmar |

[Captura da tela](capturas/AT-03.png)

<a id="at-04-nova-os"></a>

#### AT-04 · Nova O.S.

**Destino** · [Tela observada](https://atendeos.com.br/app/nova-os).

**Ações e controles visíveis** · Sair · Pesquisar cliente · + Adicionar equipamento · + Adicionar serviço · + Item avulso · Salvar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Tipo de O.S. * | select-one | Indicado como obrigatório | Selecione..., Corretiva, Preventiva, Preditiva, Garantia |
| Status | select-one | A confirmar | Pendente, Em execução |
| Data/hora da solicitação | datetime-local | A confirmar | A confirmar |
| Data/hora agendada com cliente | datetime-local | A confirmar | A confirmar |
| Duração prevista (min) | number | A confirmar | A confirmar |
| Observações internas | textarea | A confirmar | A confirmar |

[Captura da tela](capturas/AT-04.png)

<a id="at-05-agenda"></a>

#### AT-05 · Agenda

**Destino** · [Tela observada](https://atendeos.com.br/app/agenda).

**Ações e controles visíveis** · Sair · Hoje · Anterior · Próximo · Dia · Semana · Mês · Lista.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Técnico | select-one | A confirmar | Todos, Sem técnico |

[Captura da tela](capturas/AT-05.png)

<a id="at-06-planos-de-manutencao"></a>

#### AT-06 · Planos de manutenção

**Destino** · [Tela observada](https://atendeos.com.br/app/planos).

**Ações e controles visíveis** · Sair · + Novo plano.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Controle sem rótulo | select-one | A confirmar | Todos os status, Ativos, Pausados, Encerrados |

[Captura da tela](capturas/AT-06.png)

<a id="at-07-relatorios"></a>

#### AT-07 · Relatórios

**Destino** · [Tela observada](https://atendeos.com.br/app/relatorios).

**Ações e controles visíveis** · Sair · Gerar relatório · Exportar Excel · Exportar PDF.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Data abertura — de | date | A confirmar | A confirmar |
| Data abertura — até | date | A confirmar | A confirmar |
| Status | select-one | A confirmar | Todos, Pendente, Em execução, Finalizada, Excluída |
| Tipo de OS | select-one | A confirmar | Todos, Corretiva, Preventiva, Preditiva, Garantia, Outro |
| Técnico | select-one | A confirmar | Todos |

[Captura da tela](capturas/AT-07.png)

<a id="at-08-paineis-dashboards"></a>

#### AT-08 · Painéis / Dashboards

**Destino** · [Tela observada](https://atendeos.com.br/app/paineis).

**Ações e controles visíveis** · Sair.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Controle sem rótulo | date | A confirmar | A confirmar |
| Controle sem rótulo | date | A confirmar | A confirmar |
| Controle sem rótulo | select-one | A confirmar | Todos, Corretiva, Preventiva, Preditiva, Garantia, Outro |

[Captura da tela](capturas/AT-08.png)

<a id="at-09-empresa"></a>

#### AT-09 · Empresa

**Destino** · [Tela observada](https://atendeos.com.br/app/empresa).

**Ações e controles visíveis** · Sair · Reenviar link · Enviar · Salvar dados.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| CNPJ | text | A confirmar | A confirmar |
| Razão Social * | text | Indicado como obrigatório | Limite indicado de 150 caracteres |
| Nome Fantasia | text | A confirmar | Limite indicado de 150 caracteres |
| E-mail * | email | Indicado como obrigatório | Limite indicado de 150 caracteres |
| Celular / WhatsApp * | text | Indicado como obrigatório | Limite indicado de 15 caracteres |
| CEP | text | A confirmar | Limite indicado de 9 caracteres |
| Logradouro | text | A confirmar | Limite indicado de 150 caracteres |
| Número | text | A confirmar | Limite indicado de 10 caracteres |
| Bairro | text | A confirmar | Limite indicado de 100 caracteres |
| Cidade | text | A confirmar | Limite indicado de 100 caracteres |
| UF | text | A confirmar | A confirmar |

[Captura da tela](capturas/AT-09.png)

<a id="at-10-tecnicos"></a>

#### AT-10 · Técnicos

**Destino** · [Tela observada](https://atendeos.com.br/app/tecnicos).

**Ações e controles visíveis** · Sair · + Novo técnico · Pesquisar.

**Colunas observadas** · NOME, CPF, CELULAR, LOGIN, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nome completo... | text | A confirmar | A confirmar |

[Captura da tela](capturas/AT-10.png)

<a id="at-11-clientes"></a>

#### AT-11 · Clientes

**Destino** · [Tela observada](https://atendeos.com.br/app/clientes).

**Ações e controles visíveis** · Sair · Importar clientes · + Novo cliente.

**Colunas observadas** · TIPO, RAZÃO SOCIAL / NOME, CNPJ / CPF, CONTATO, CIDADE, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Razão Social / Nome... | text | A confirmar | A confirmar |
| CNPJ... | text | A confirmar | A confirmar |
| CPF... | text | A confirmar | A confirmar |

[Captura da tela](capturas/AT-11.png)

<a id="at-12-equipamentos"></a>

#### AT-12 · Equipamentos

**Destino** · [Tela observada](https://atendeos.com.br/app/equipamentos).

**Ações e controles visíveis** · Sair · + Novo equipamento.

**Colunas observadas** · CLIENTE, EQUIPAMENTO, Nº DE SÉRIE, LOCAL DE INSTALAÇÃO, CIDADE, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Controle sem rótulo | select-one | A confirmar | Todos os clientes |
| Nome, nº de série, modelo... | text | A confirmar | Limite indicado de 100 caracteres |
| Controle sem rótulo | select-one | A confirmar | Ativos, Inativos, Todos os status |

[Captura da tela](capturas/AT-12.png)

<a id="at-13-checklists"></a>

#### AT-13 · Checklists

**Destino** · [Tela observada](https://atendeos.com.br/app/checklists).

**Ações e controles visíveis** · Sair · + Novo checklist · Editar · Remover.

**Colunas observadas** · NOME, ITENS, CRIADO EM, AÇÕES.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/AT-13.png)

<a id="at-14-configuracoes"></a>

#### AT-14 · Configurações

**Destino** · [Tela observada](https://atendeos.com.br/app/configuracoes).

**Ações e controles visíveis** · Sair · Funcionalidades · Campos do equipamento · Integração Sigem · Tempo de execução de serviço · Tempo de deslocamento · Carimbo de geolocalização nas fotos · Serviço sem equipamento na OS · Técnico adiciona/remove equipamento na OS · PMOC (ar-condicionado) · Frota · Enviar relatório ao cliente ao concluir.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/AT-14.png)

<a id="atf-01-formulario-de-novo-cliente"></a>

#### ATF-01 · Formulário de novo cliente

**Destino** · [Tela observada](https://atendeos.com.br/app/clientes).

**Ações e controles visíveis** · Sair · Importar clientes · + Novo cliente · Replicar endereço do cliente · Remover equipamento · + Adicionar equipamento · Salvar cliente · Cancelar.

**Colunas observadas** · TIPO, RAZÃO SOCIAL / NOME, CNPJ / CPF, CONTATO, CIDADE, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Razão Social / Nome... | text | A confirmar | A confirmar |
| CNPJ... | text | A confirmar | A confirmar |
| CPF... | text | A confirmar | A confirmar |
| Pessoa Jurídica | radio | A confirmar | A confirmar |
| Pessoa Física | radio | A confirmar | A confirmar |
| CNPJ * | text | Indicado como obrigatório | Exemplo no campo 00.000.000/0001-00 · Limite indicado de 18 caracteres |
| Razão Social * | text | Indicado como obrigatório | Limite indicado de 150 caracteres |
| Nome Fantasia | text | A confirmar | Limite indicado de 150 caracteres |
| Nome do contato | text | A confirmar | Limite indicado de 100 caracteres |
| E-mail | email | A confirmar | Limite indicado de 150 caracteres |
| Telefone | text | A confirmar | Limite indicado de 15 caracteres |
| WhatsApp | text | A confirmar | Limite indicado de 15 caracteres |
| Status | select-one | A confirmar | Ativo, Inativo |
| CEP | text | A confirmar | Exemplo no campo 00000-000 · Limite indicado de 9 caracteres |
| Logradouro | text | A confirmar | Limite indicado de 150 caracteres |
| Número | text | A confirmar | Limite indicado de 10 caracteres |
| Complemento | text | A confirmar | Limite indicado de 100 caracteres |
| Bairro | text | A confirmar | Limite indicado de 100 caracteres |
| Cidade | text | A confirmar | Limite indicado de 100 caracteres |
| UF | select-one | A confirmar | AC, AL, AP, AM, BA, CE, DF, ES, GO, MA, MT, MS, MG, PA, PB, PR, PE, PI, RJ, RN, RS, RO, RR, SC, SP |
| Observações | textarea | A confirmar | A confirmar |
| Nome do equipamento * | text | Indicado como obrigatório | Limite indicado de 100 caracteres |
| Fabricante | text | A confirmar | Limite indicado de 100 caracteres |
| Marca | text | A confirmar | Limite indicado de 100 caracteres |
| Modelo | text | A confirmar | Limite indicado de 100 caracteres |
| Nº de série (ID) | text | A confirmar | Limite indicado de 100 caracteres |
| Sistema | select-one | A confirmar | Selecione..., CFTV, Alarme, Cerca elétrica, Controle de acesso, Interfonia, Portão automático, Outro |
| Pontos ligados (câmeras, zonas, leitores ou ramais) (un.) | text | A confirmar | Limite indicado de 15 caracteres |
| Capacidade da central (canais, zonas ou ramais) | text | A confirmar | Limite indicado de 15 caracteres |
| Comunicação / acesso remoto | select-one | A confirmar | Selecione..., Nenhum, Linha telefônica, GPRS / chip, Ethernet / IP, Wi-Fi, Nuvem / app, Mais de um |
| IP ou ID do acesso remoto (nunca a senha) | text | A confirmar | A confirmar |
| Tecnologia do CFTV | select-one | A confirmar | Selecione..., Analógico / HD (coaxial, balun), IP / PoE, Misto, Não se aplica |
| Armazenamento (TB) | text | A confirmar | Limite indicado de 15 caracteres |
| Retenção de imagens exigida (contrato ou lei) (dias) | text | A confirmar | Limite indicado de 15 caracteres |
| Bateria (ex.: 12 V 7 Ah, trocada em 03/2026) | text | A confirmar | A confirmar |
| Data de instalação e garantia até | text | A confirmar | A confirmar |
| Propriedade do equipamento | select-one | A confirmar | Selecione..., Do cliente, Da empresa (comodato ou locação) |
| Local de instalação | text | A confirmar | Limite indicado de 100 caracteres |
| Status | select-one | A confirmar | Ativo, Inativo |
| Descrição do equipamento | textarea | A confirmar | A confirmar |
| CEP * | text | Indicado como obrigatório | Exemplo no campo 00000-000 · Limite indicado de 9 caracteres |
| Logradouro | text | A confirmar | Limite indicado de 150 caracteres |
| Número * | text | Indicado como obrigatório | Limite indicado de 10 caracteres |
| Complemento | text | A confirmar | Limite indicado de 100 caracteres |
| Bairro | text | A confirmar | Limite indicado de 100 caracteres |
| Cidade | text | A confirmar | Limite indicado de 100 caracteres |
| UF | select-one | A confirmar | AC, AL, AP, AM, BA, CE, DF, ES, GO, MA, MT, MS, MG, PA, PB, PR, PE, PI, RJ, RN, RS, RO, RR, SC, SP |

[Captura da tela](capturas/ATF-01.png)

<a id="atf-02-formulario-de-novo-equipamento"></a>

#### ATF-02 · Formulário de novo equipamento

**Destino** · [Tela observada](https://atendeos.com.br/app/equipamentos).

**Seções visíveis** · Novo equipamento.

**Ações e controles visíveis** · Sair · + Novo equipamento · × · Salvar equipamento · Cancelar.

**Colunas observadas** · CLIENTE, EQUIPAMENTO, Nº DE SÉRIE, LOCAL DE INSTALAÇÃO, CIDADE, STATUS, AÇÃO.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Controle sem rótulo | select-one | A confirmar | Todos os clientes |
| Nome, nº de série, modelo... | text | A confirmar | Limite indicado de 100 caracteres |
| Controle sem rótulo | select-one | A confirmar | Ativos, Inativos, Todos os status |
| Cliente * | select-one | Indicado como obrigatório | Selecione o cliente... |
| Nome do equipamento * | text | Indicado como obrigatório | Limite indicado de 100 caracteres |
| Fabricante | text | A confirmar | Limite indicado de 100 caracteres |
| Marca | text | A confirmar | Limite indicado de 100 caracteres |
| Modelo | text | A confirmar | Limite indicado de 100 caracteres |
| Nº de série (ID) | text | A confirmar | Limite indicado de 100 caracteres |
| Sistema | select-one | A confirmar | Selecione..., CFTV, Alarme, Cerca elétrica, Controle de acesso, Interfonia, Portão automático, Outro |
| Pontos ligados (câmeras, zonas, leitores ou ramais) (un.) | text | A confirmar | Limite indicado de 15 caracteres |
| Capacidade da central (canais, zonas ou ramais) | text | A confirmar | Limite indicado de 15 caracteres |
| Comunicação / acesso remoto | select-one | A confirmar | Selecione..., Nenhum, Linha telefônica, GPRS / chip, Ethernet / IP, Wi-Fi, Nuvem / app, Mais de um |
| IP ou ID do acesso remoto (nunca a senha) | text | A confirmar | A confirmar |
| Tecnologia do CFTV | select-one | A confirmar | Selecione..., Analógico / HD (coaxial, balun), IP / PoE, Misto, Não se aplica |
| Armazenamento (TB) | text | A confirmar | Limite indicado de 15 caracteres |
| Retenção de imagens exigida (contrato ou lei) (dias) | text | A confirmar | Limite indicado de 15 caracteres |
| Bateria (ex.: 12 V 7 Ah, trocada em 03/2026) | text | A confirmar | A confirmar |
| Data de instalação e garantia até | text | A confirmar | A confirmar |
| Propriedade do equipamento | select-one | A confirmar | Selecione..., Do cliente, Da empresa (comodato ou locação) |
| Local de instalação | text | A confirmar | Limite indicado de 100 caracteres |
| Status | select-one | A confirmar | Ativo, Inativo |
| Descrição do equipamento | textarea | A confirmar | A confirmar |
| CEP * | text | Indicado como obrigatório | Exemplo no campo 00000-000 · Limite indicado de 9 caracteres |
| Logradouro | text | A confirmar | Limite indicado de 150 caracteres |
| Número * | text | Indicado como obrigatório | Limite indicado de 10 caracteres |
| Complemento | text | A confirmar | Limite indicado de 100 caracteres |
| Bairro | text | A confirmar | Limite indicado de 100 caracteres |
| Cidade | text | A confirmar | Limite indicado de 100 caracteres |
| UF | select-one | A confirmar | AC, AL, AP, AM, BA, CE, DF, ES, GO, MA, MT, MS, MG, PA, PB, PR, PE, PI, RJ, RN, RS, RO, RR, SC, SP |

[Captura da tela](capturas/ATF-02.png)

<a id="atf-03-formulario-de-checklist"></a>

#### ATF-03 · Formulário de checklist

**Destino** · [Tela observada](https://atendeos.com.br/app/checklists).

**Ações e controles visíveis** · Sair · + Novo checklist · + Adicionar item · Criar checklist · Cancelar · Editar · Remover.

**Colunas observadas** · NOME, ITENS, CRIADO EM, AÇÕES.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nome * | text | Indicado como obrigatório | Limite indicado de 100 caracteres |
| Descrição | text | A confirmar | A confirmar |
| Descrição do item 1 | textarea | A confirmar | A confirmar |
| Tipo de resposta do item 1 | select-one | A confirmar | Sim/Não/N/A, Número, Texto, Seleção |
| Obrigatório | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/ATF-03.png)

<a id="atf-04-seletor-de-cliente-na-os"></a>

#### ATF-04 · Seletor de cliente na O.S.

**Destino** · [Tela observada](https://atendeos.com.br/app/nova-os).

**Seções visíveis** · Selecionar cliente.

**Ações e controles visíveis** · Sair · Pesquisar cliente · + Adicionar equipamento · + Adicionar serviço · Carregar · + Item avulso · Salvar · ×.

**Colunas observadas** · RAZÃO SOCIAL, CNPJ/CPF, CIDADE.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Tipo de O.S. * | select-one | Indicado como obrigatório | Selecione..., Corretiva, Preventiva, Preditiva, Garantia |
| Status | select-one | A confirmar | Pendente, Em execução |
| Data/hora da solicitação | datetime-local | A confirmar | A confirmar |
| Data/hora agendada com cliente | datetime-local | A confirmar | A confirmar |
| Duração prevista (min) | number | A confirmar | A confirmar |
| Observações internas | textarea | A confirmar | A confirmar |
| Controle sem rótulo | select-one | A confirmar | Carregar checklist, CFTV — preventiva, Alarme — preventiva, Cerca elétrica — preventiva, Cerca elétrica — vistoria anual da instalação, Controle de acesso — preventiva, Interfonia — preventiva, Portão automático, Chamado / corretiva |
| Buscar por nome, razão social ou CPF/CNPJ... | text | A confirmar | Limite indicado de 100 caracteres |

[Captura da tela](capturas/ATF-04.png)

<a id="atf-05-equipamento-na-os"></a>

#### ATF-05 · Equipamento na O.S.

O destino foi identificado, mas a abertura não ficou disponível na sessão de teste.

<a id="atf-06-servico-na-os"></a>

#### ATF-06 · Serviço na O.S.

O destino foi identificado, mas a abertura não ficou disponível na sessão de teste.

<a id="atf-07-item-avulso-na-os"></a>

#### ATF-07 · Item avulso na O.S.

**Destino** · [Tela observada](https://atendeos.com.br/app/nova-os).

**Ações e controles visíveis** · Sair · Pesquisar cliente · + Adicionar equipamento · + Adicionar serviço · Carregar · + Item avulso · Sim · Não · N/A · × · Salvar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Tipo de O.S. * | select-one | Indicado como obrigatório | Selecione..., Corretiva, Preventiva, Preditiva, Garantia |
| Status | select-one | A confirmar | Pendente, Em execução |
| Data/hora da solicitação | datetime-local | A confirmar | A confirmar |
| Data/hora agendada com cliente | datetime-local | A confirmar | A confirmar |
| Duração prevista (min) | number | A confirmar | A confirmar |
| Observações internas | textarea | A confirmar | A confirmar |
| Controle sem rótulo | select-one | A confirmar | Carregar checklist, CFTV — preventiva, Alarme — preventiva, Cerca elétrica — preventiva, Cerca elétrica — vistoria anual da instalação, Controle de acesso — preventiva, Interfonia — preventiva, Portão automático, Chamado / corretiva |
| Obrigatório | text | A confirmar | A confirmar |
| Obrigatório | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/ATF-07.png)

## Funções e fluxos combinados

A edição para segurança eletrônica anuncia cadastro de aparelhos, ordens, checklist com faixas, fotos, assinaturas e relatório de visita.

**Fluxo investigado** · Aparelho → chamado → checklist técnico → prévia de relatório.

**Procedimento e verificações** · Confira se um aparelho fictício fornece os campos ao checklist e ao relatório, se a validação muda o resultado e se a conclusão fica no histórico. Pare antes de compartilhar a prévia.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → equipamento | Cliente com identificação e endereço | Confira se a ficha do cliente abre o cadastro associado de equipamento e reaproveita o endereço. | Formulário observado com Replicar endereço do cliente. |
| Cliente → O.S. → serviço ou item avulso | Cliente selecionado e tipo de ordem escolhido | Confira o que muda no formulário após escolher equipamento, serviço ou item avulso. Observe os campos habilitados antes de salvar. | Busca de cliente e item avulso abertos. Equipamento e serviço ficaram pendentes. |
| Checklist → atendimento → relatório | Checklist criado e O.S. associada | Confira se o modelo pode ser escolhido na ordem, se campos obrigatórios impedem o fechamento e se o relatório usa as respostas. | Tela de checklist aberta. Encadeamento pendente. |

## Pendências de cobertura

- Painel acessado. O inventário identifica os destinos observados e os limites exibidos pela oferta disponível.
- Nova O.S. (AT-04) abre seleção de cliente e botões para adicionar equipamento, serviço ou item avulso. O tipo da ordem oferece Corretiva, Preventiva, Preditiva ou Garantia. As telas de cadastro correspondentes ficam em AT-11 a AT-13.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- Conferir formulários condicionais, perfis adicionais e portais web, quando oferecidos.
