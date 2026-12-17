// Gerado de Sistemas/Analises por tools/gerar-inventarios-tonni.py.
window.TonniInventario = [
  {
    "id": "agl-recarga",
    "nome": "AGL Recarga",
    "fonte": "Sistemas/Analises/estacoes-de-recarga-de-veiculos-eletricos/agl-recarga/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Entrada web",
        "linha": 18,
        "ancora": "p-01-entrada-web",
        "campos": [
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · seu@email.com",
            "linha": 26
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Digite sua senha",
            "linha": 27
          }
        ],
        "acoes": [
          "Entrar",
          "Entrar como demonstração"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "acoesLinha": 22
      },
      {
        "id": "S-01",
        "titulo": "Histórico de sessões",
        "linha": 50,
        "ancora": "s-01-historico-de-sessoes",
        "campos": [
          {
            "rotulo": "Selecionar data",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 60
          }
        ],
        "acoes": [
          "Dia anterior",
          "Próximo dia"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Histórico de Sessões"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 54,
        "acoesLinha": 56
      },
      {
        "id": "S-02",
        "titulo": "Status dos Carregadores",
        "linha": 66,
        "ancora": "s-02-status-dos-carregadores",
        "campos": [],
        "acoes": [
          "Atualizar"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Status dos Carregadores"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 70,
        "acoesLinha": 72
      },
      {
        "id": "S-03",
        "titulo": "Dashboard",
        "linha": 80,
        "ancora": "s-03-dashboard",
        "campos": [
          {
            "rotulo": "Mês",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 90
          },
          {
            "rotulo": "Ano",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 91
          }
        ],
        "acoes": [
          "Atualizar Dados",
          "Exportar PDF",
          "Novembro",
          "2026",
          "Ver composição da receita"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Dashboard"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 84,
        "acoesLinha": 86
      },
      {
        "id": "S-04",
        "titulo": "Usuários",
        "linha": 97,
        "ancora": "s-04-usuarios",
        "campos": [
          {
            "rotulo": "Buscar por email...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 105
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Usuários Cadastrados"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 101
      },
      {
        "id": "S-05",
        "titulo": "Recarga+",
        "linha": 111,
        "ancora": "s-05-recarga",
        "campos": [
          {
            "rotulo": "Mês",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 121
          },
          {
            "rotulo": "Ano",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 122
          },
          {
            "rotulo": "Buscar por email...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 123
          }
        ],
        "acoes": [
          "Novembro",
          "2026",
          "Mostrar consumo do mês",
          "Mostrar saldo pendente",
          "Atualizar usuários"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "AGL Recarga+"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 115,
        "acoesLinha": 117
      },
      {
        "id": "S-06",
        "titulo": "Sala VIP",
        "linha": 129,
        "ancora": "s-06-sala-vip",
        "campos": [
          {
            "rotulo": "Digite a nova senha",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 139
          }
        ],
        "acoes": [
          "Sala",
          "Usuários (8)",
          "Atualizar Senha"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Sala VIP"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 133,
        "acoesLinha": 135
      },
      {
        "id": "S-07",
        "titulo": "Configurações",
        "linha": 145,
        "ancora": "s-07-configuracoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Configurações"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 149
      },
      {
        "id": "S-08",
        "titulo": "Dashboard · Composição da receita",
        "linha": 157,
        "ancora": "s-08-dashboard-composicao-da-receita",
        "campos": [
          {
            "rotulo": "Mês",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 167
          },
          {
            "rotulo": "Ano",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 168
          }
        ],
        "acoes": [
          "Atualizar Dados",
          "Exportar PDF",
          "Novembro",
          "2026",
          "Ver composição da receita"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Dashboard",
          "Receita por forma de pagamento",
          "Custos de pagamento",
          "Cálculo da plataforma"
        ],
        "capturas": [
          "capturas/S-08.png"
        ],
        "secoesLinha": 161,
        "acoesLinha": 163
      },
      {
        "id": "S-09",
        "titulo": "Sala VIP · Usuários",
        "linha": 174,
        "ancora": "s-09-sala-vip-usuarios",
        "campos": [],
        "acoes": [
          "Sala",
          "Usuários (8)"
        ],
        "colunas": [],
        "secoes": [
          "Painel Admin",
          "Sala VIP"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 178,
        "acoesLinha": 180
      },
      {
        "id": "S-10",
        "titulo": "Seleção de conectores e tarifa",
        "linha": 188,
        "ancora": "s-10-selecao-de-conectores-e-tarifa",
        "campos": [],
        "acoes": [
          "Entendi",
          "Fechar"
        ],
        "colunas": [],
        "secoes": [
          "Não conecte o plug no carro ainda"
        ],
        "capturas": [
          "capturas/S-10.png"
        ],
        "secoesLinha": 192,
        "acoesLinha": 194
      }
    ],
    "recorrentes": [
      "Configurações Gerenciar configurações",
      "Dashboard Visão geral do sistema",
      "Histórico Sessões de carregamento",
      "Recarga+ Cashback progressivo",
      "Sair do Painel",
      "Sala VIP Check-in e acesso",
      "Status dos Carregadores Resumo de conectividade",
      "Usuários Usuários cadastrados"
    ],
    "lacunas": [
      {
        "texto": "A demonstração permite examinar os dois percursos. O início e encerramento de uma recarga física, a movimentação de saldo e a alteração de senhas dependem de um ambiente autorizado com equipamento de teste.",
        "linha": 218
      },
      {
        "texto": "Menus e controles condicionais dependem dos carregadores, estações, usuários e sessões cadastrados.",
        "linha": 219
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 220
      }
    ]
  },
  {
    "id": "apostol-csms",
    "nome": "Apostol CSMS (ChargeMeCar)",
    "fonte": "Sistemas/Analises/estacoes-de-recarga-de-veiculos-eletricos/apostol-csms/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Entrada · driver",
        "linha": 18,
        "ancora": "p-01-entrada-driver",
        "campos": [
          {
            "rotulo": "Email",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · you@example.com",
            "linha": 28
          },
          {
            "rotulo": "Password",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Enter password",
            "linha": 29
          }
        ],
        "acoes": [
          "Sign In",
          "Sign in with Google",
          "Forgot password?",
          "Register"
        ],
        "colunas": [],
        "secoes": [
          "Charging Station Management System",
          "Sign In"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "S-01",
        "titulo": "Mapa do motorista",
        "linha": 47,
        "ancora": "s-01-mapa-do-motorista",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 55
          },
          {
            "rotulo": "Disponibilidade",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Opções · All, Available, Occupied",
            "linha": 56
          },
          {
            "rotulo": "Tipo de conector",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 57
          }
        ],
        "acoes": [
          "My Location"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-01.png"
        ],
        "acoesLinha": 51
      },
      {
        "id": "S-02",
        "titulo": "Sessions",
        "linha": 63,
        "ancora": "s-02-sessions",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 71
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Sessions"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 67
      },
      {
        "id": "S-03",
        "titulo": "Wallet",
        "linha": 77,
        "ancora": "s-03-wallet",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 87
          }
        ],
        "acoes": [
          "Top up",
          "Add Card"
        ],
        "colunas": [],
        "secoes": [
          "Wallet"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 81,
        "acoesLinha": 83
      },
      {
        "id": "S-04",
        "titulo": "Invoices",
        "linha": 93,
        "ancora": "s-04-invoices",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 101
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Invoices"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 97
      },
      {
        "id": "S-05",
        "titulo": "Payments",
        "linha": 107,
        "ancora": "s-05-payments",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 115
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Payments"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 111
      },
      {
        "id": "S-06",
        "titulo": "Profile",
        "linha": 121,
        "ancora": "s-06-profile",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 131
          },
          {
            "rotulo": "Login",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 132
          },
          {
            "rotulo": "First Name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 133
          },
          {
            "rotulo": "Last Name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 134
          },
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 135
          },
          {
            "rotulo": "Middle Name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 136
          },
          {
            "rotulo": "Phone",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · +79001234567",
            "linha": 137
          },
          {
            "rotulo": "Current Password",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 138
          },
          {
            "rotulo": "New Password",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 139
          }
        ],
        "acoes": [
          "Save",
          "Delete my profile"
        ],
        "colunas": [],
        "secoes": [
          "driver"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 125,
        "acoesLinha": 127
      },
      {
        "id": "S-07",
        "titulo": "Mapa · Tipo de conector",
        "linha": 145,
        "ancora": "s-07-mapa-tipo-de-conector",
        "campos": [
          {
            "rotulo": "Search stations, clients...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 153
          },
          {
            "rotulo": "Disponibilidade",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Opções · All, Available, Occupied",
            "linha": 154
          },
          {
            "rotulo": "Tipo de conector",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 155
          }
        ],
        "acoes": [
          "My Location"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-07.png"
        ],
        "acoesLinha": 149
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "A credencial pública anunciada para operador foi recusada. Os módulos administrativos do operador ficaram pendentes.",
        "linha": 177
      },
      {
        "texto": "A conta demonstrativa de motorista permitiu consultar a interface. Cobranças, recargas físicas, pagamentos e alterações do perfil precisam de validação em ambiente próprio.",
        "linha": 178
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 179
      }
    ]
  },
  {
    "id": "linkchargehub",
    "nome": "LinkChargeHub",
    "fonte": "Sistemas/Analises/estacoes-de-recarga-de-veiculos-eletricos/linkchargehub/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Login público da demonstração",
        "linha": 18,
        "ancora": "p-01-login-publico-da-demonstracao",
        "campos": [
          {
            "rotulo": "Username",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 26
          },
          {
            "rotulo": "Password",
            "tipo": "password",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 27
          }
        ],
        "acoes": [
          "Log In"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "acoesLinha": 22
      },
      {
        "id": "S-01",
        "titulo": "Painel demonstrativo",
        "linha": 70,
        "ancora": "s-01-painel-demonstrativo",
        "campos": [
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 80
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 81
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 82
          }
        ],
        "acoes": [
          "Query",
          "Today",
          "Yesterday",
          "Last 7 Days",
          "Last 30 Days",
          "This Month",
          "Last Month",
          "Last 12 Months",
          "LinkCharge",
          "Home",
          "Site Monitoring"
        ],
        "colunas": [],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 74,
        "acoesLinha": 76
      },
      {
        "id": "S-02",
        "titulo": "Site Monitoring",
        "linha": 88,
        "ancora": "s-02-site-monitoring",
        "campos": [
          {
            "rotulo": "Search pile name / code",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 98
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 99
          },
          {
            "rotulo": "All Stations",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 100
          }
        ],
        "acoes": [
          "LIVE",
          "Refresh Now",
          "Dark mode",
          "Fullscreen",
          "LinkCharge",
          "Home",
          "Site Monitoring"
        ],
        "colunas": [],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 92,
        "acoesLinha": 94
      },
      {
        "id": "S-03",
        "titulo": "Charging Orders",
        "linha": 106,
        "ancora": "s-03-charging-orders",
        "campos": [
          {
            "rotulo": "Please enter order number",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 118
          },
          {
            "rotulo": "Please select order status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 119
          },
          {
            "rotulo": "Please select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 120
          },
          {
            "rotulo": "Please enter user name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 121
          },
          {
            "rotulo": "Please enter pile number",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 122
          },
          {
            "rotulo": "Please enter gun number",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 123
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 124
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 125
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 126
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 127
          }
        ],
        "acoes": [
          "Delete",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Orders"
        ],
        "colunas": [
          "Order No / Nickname",
          "Station / Pile Code",
          "Plate Number",
          "Charge Duration",
          "Charge KWh",
          "Order Status",
          "Abnormal",
          "Currency",
          "Order Amount",
          "Paid Amount",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 110,
        "acoesLinha": 112,
        "colunasLinha": 114
      },
      {
        "id": "S-04",
        "titulo": "Coupon List",
        "linha": 133,
        "ancora": "s-04-coupon-list",
        "campos": [
          {
            "rotulo": "Enter coupon name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 145
          },
          {
            "rotulo": "Coupon Type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 146
          },
          {
            "rotulo": "Select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 147
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 148
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 149
          }
        ],
        "acoes": [
          "Add",
          "Delete",
          "Edit",
          "Grant",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Coupon List",
          "Issue Records"
        ],
        "colunas": [
          "Coupon Name",
          "Type",
          "Discount",
          "Threshold",
          "Scope",
          "Claim Period",
          "Validity",
          "Issued/Total",
          "Claim Scenes",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 137,
        "acoesLinha": 139,
        "colunasLinha": 141
      },
      {
        "id": "S-05",
        "titulo": "Issue Records",
        "linha": 155,
        "ancora": "s-05-issue-records",
        "campos": [
          {
            "rotulo": "Nickname/Email/User ID",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 167
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 168
          },
          {
            "rotulo": "Select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 169
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 2",
            "linha": 170
          }
        ],
        "acoes": [
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Coupon List",
          "Issue Records"
        ],
        "colunas": [
          "User",
          "Coupon Name",
          "Type",
          "Actual Discount",
          "Validity",
          "Status",
          "Source",
          "Claim Time",
          "Use Time",
          "Order No"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 159,
        "acoesLinha": 161,
        "colunasLinha": 163
      },
      {
        "id": "S-06",
        "titulo": "User Groups",
        "linha": 176,
        "ancora": "s-06-user-groups",
        "campos": [
          {
            "rotulo": "Please enter group name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 188
          },
          {
            "rotulo": "Please select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 189
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 190
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 191
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "User Groups",
          "Users",
          "Charging Cards",
          "Withdrawal Requests"
        ],
        "colunas": [
          "ID",
          "Group Name",
          "Free Charging",
          "Discount Percent",
          "Manage Permission",
          "User Count",
          "Status",
          "Create Time",
          "Update Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 180,
        "acoesLinha": 182,
        "colunasLinha": 184
      },
      {
        "id": "S-07",
        "titulo": "Users · User Management",
        "linha": 197,
        "ancora": "s-07-users-user-management",
        "campos": [
          {
            "rotulo": "Enter username",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 209
          },
          {
            "rotulo": "Enter nickname",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 210
          },
          {
            "rotulo": "Enter email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 211
          },
          {
            "rotulo": "Select gender",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 212
          },
          {
            "rotulo": "Select account status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 213
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 214
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 4",
            "linha": 215
          }
        ],
        "acoes": [
          "Balance Flow",
          "Recharge",
          "Disable Account",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "User Groups",
          "Users",
          "Charging Cards",
          "Withdrawal Requests"
        ],
        "colunas": [
          "User ID",
          "Username",
          "Nickname",
          "Hobbies",
          "Email",
          "Gender",
          "Cars",
          "Balance",
          "Account Status",
          "Last Login",
          "Register Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 201,
        "acoesLinha": 203,
        "colunasLinha": 205
      },
      {
        "id": "S-08",
        "titulo": "Charging Cards",
        "linha": 221,
        "ancora": "s-08-charging-cards",
        "campos": [
          {
            "rotulo": "Enter card no.",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 233
          },
          {
            "rotulo": "Card status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 234
          },
          {
            "rotulo": "PHP",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 235
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 236
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 237
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Recharge",
          "Delete",
          "Import",
          "Export",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "User Groups",
          "Users",
          "Charging Cards",
          "Withdrawal Requests"
        ],
        "colunas": [
          "Card No.",
          "Balance",
          "Total Recharge",
          "Total Consume",
          "Currency",
          "Status",
          "Create Time",
          "Remark",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-08.png"
        ],
        "secoesLinha": 225,
        "acoesLinha": 227,
        "colunasLinha": 229
      },
      {
        "id": "S-09",
        "titulo": "Withdrawal Requests",
        "linha": 243,
        "ancora": "s-09-withdrawal-requests",
        "campos": [
          {
            "rotulo": "Application no. / user / payee account",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 255
          },
          {
            "rotulo": "Select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 256
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 257
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 258
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 259
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 260
          }
        ],
        "acoes": [
          "Approve",
          "Reject",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "User Groups",
          "Users",
          "Charging Cards",
          "Withdrawal Requests"
        ],
        "colunas": [
          "Application No.",
          "User",
          "Withdrawal Amount",
          "Payee Method",
          "Payee Account",
          "Status",
          "Applied At",
          "Audit Info",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 247,
        "acoesLinha": 249,
        "colunasLinha": 251
      },
      {
        "id": "S-10",
        "titulo": "Models",
        "linha": 266,
        "ancora": "s-10-models",
        "campos": [
          {
            "rotulo": "Please enter model name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 278
          },
          {
            "rotulo": "Please enter model code",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 279
          },
          {
            "rotulo": "Please select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 280
          }
        ],
        "acoes": [
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Models",
          "Stations",
          "Chargers",
          "Connectors"
        ],
        "colunas": [
          "Model Name",
          "Model Code",
          "Protocol",
          "Current Type",
          "Max Power(kW)",
          "Pile Type",
          "Status",
          "Update Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-10.png"
        ],
        "secoesLinha": 270,
        "acoesLinha": 272,
        "colunasLinha": 274
      },
      {
        "id": "S-11",
        "titulo": "Stations",
        "linha": 286,
        "ancora": "s-11-stations",
        "campos": [
          {
            "rotulo": "Please enter station name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 298
          },
          {
            "rotulo": "Please enter station code",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 299
          },
          {
            "rotulo": "Station Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 300
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 301
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 302
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Export",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Models",
          "Stations",
          "Chargers",
          "Connectors"
        ],
        "colunas": [
          "Station Name",
          "Station Code",
          "Contact Phone",
          "Pile Count",
          "Max Power(KW)",
          "Business Hours",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-11.png"
        ],
        "secoesLinha": 290,
        "acoesLinha": 292,
        "colunasLinha": 294
      },
      {
        "id": "S-12",
        "titulo": "Chargers",
        "linha": 308,
        "ancora": "s-12-chargers",
        "campos": [
          {
            "rotulo": "Please enter pile name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 320
          },
          {
            "rotulo": "Please enter pile code",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 321
          },
          {
            "rotulo": "Please select station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 322
          },
          {
            "rotulo": "Current Type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 323
          },
          {
            "rotulo": "Please select pile type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 324
          },
          {
            "rotulo": "Pile Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 325
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 326
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 327
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Export",
          "0",
          "2",
          "5",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Models",
          "Stations",
          "Chargers",
          "Connectors"
        ],
        "colunas": [
          "Charger",
          "Station",
          "Pile Model",
          "Params",
          "Protocol",
          "Gun Count",
          "Run Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-12.png"
        ],
        "secoesLinha": 312,
        "acoesLinha": 314,
        "colunasLinha": 316
      },
      {
        "id": "S-13",
        "titulo": "Connectors",
        "linha": 333,
        "ancora": "s-13-connectors",
        "campos": [
          {
            "rotulo": "Please select pile",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 345
          },
          {
            "rotulo": "Please select station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 346
          },
          {
            "rotulo": "Please enter gun code",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 347
          },
          {
            "rotulo": "Please select current type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 348
          },
          {
            "rotulo": "Gun Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 349
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 350
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 4",
            "linha": 351
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Export",
          "Operation",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Models",
          "Stations",
          "Chargers",
          "Connectors"
        ],
        "colunas": [
          "Gun Code",
          "Gun No",
          "Current Type",
          "Connector Type",
          "Pile",
          "Station",
          "Max Power(kW)",
          "Max Current(A)",
          "Run Status",
          "Total Charge Count",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-13.png"
        ],
        "secoesLinha": 337,
        "acoesLinha": 339,
        "colunasLinha": 341
      },
      {
        "id": "S-14",
        "titulo": "Messages",
        "linha": 357,
        "ancora": "s-14-messages",
        "campos": [
          {
            "rotulo": "Please enter title",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 369
          },
          {
            "rotulo": "Please select message type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 370
          },
          {
            "rotulo": "Please select publish status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 371
          },
          {
            "rotulo": "Please select language",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 372
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Messages",
          "App Versions",
          "Feedback",
          "Operation Settings"
        ],
        "colunas": [
          "Cover Image",
          "Title",
          "Message Type",
          "Publish Status",
          "View Count",
          "Publish Time",
          "Create Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-14.png"
        ],
        "secoesLinha": 361,
        "acoesLinha": 363,
        "colunasLinha": 365
      },
      {
        "id": "S-15",
        "titulo": "App Versions",
        "linha": 378,
        "ancora": "s-15-app-versions",
        "campos": [
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 390
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 391
          }
        ],
        "acoes": [
          "Edit",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Messages",
          "App Versions",
          "Feedback",
          "Operation Settings"
        ],
        "colunas": [
          "Name",
          "Version",
          "Type",
          "Status",
          "Create Time",
          "Update Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-15.png"
        ],
        "secoesLinha": 382,
        "acoesLinha": 384,
        "colunasLinha": 386
      },
      {
        "id": "S-16",
        "titulo": "Feedback",
        "linha": 397,
        "ancora": "s-16-feedback",
        "campos": [
          {
            "rotulo": "Select type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 409
          },
          {
            "rotulo": "Select status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 410
          },
          {
            "rotulo": "开始日期",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 411
          },
          {
            "rotulo": "结束日期",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 412
          }
        ],
        "acoes": [
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Messages",
          "App Versions",
          "Feedback",
          "Operation Settings"
        ],
        "colunas": [
          "ID",
          "Type",
          "Content",
          "Contact",
          "Create Time",
          "Handle Time",
          "Handle Reply",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-16.png"
        ],
        "secoesLinha": 401,
        "acoesLinha": 403,
        "colunasLinha": 405
      },
      {
        "id": "S-17",
        "titulo": "Operation Settings",
        "linha": 418,
        "ancora": "s-17-operation-settings",
        "campos": [
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 430
          },
          {
            "rotulo": "支付宝开放平台应用 APPID",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 431
          },
          {
            "rotulo": "PKCS8 格式应用私钥，用于下单签名",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 432
          },
          {
            "rotulo": "用于回调验签",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 433
          },
          {
            "rotulo": "选填，默认取系统配置",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 434
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Máx. 9999",
            "linha": 435
          },
          {
            "rotulo": "Enter carbon emission factor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 436
          },
          {
            "rotulo": "Enter offline abnormal duration",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 437
          },
          {
            "rotulo": "Enter tax per kWh, e.g. 0.13",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 438
          }
        ],
        "acoes": [
          "Save",
          "支付宝",
          "微信支付",
          "PayPal",
          "Stripe",
          "v5Pay",
          "保存",
          "Add",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Messages",
          "App Versions",
          "Feedback",
          "Operation Settings"
        ],
        "colunas": [
          "No.",
          "Prepay Amount",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-17.png"
        ],
        "secoesLinha": 422,
        "acoesLinha": 424,
        "colunasLinha": 426
      },
      {
        "id": "S-18",
        "titulo": "Platform Guide",
        "linha": 444,
        "ancora": "s-18-platform-guide",
        "campos": [],
        "acoes": [
          "Get started",
          "Open page",
          "My pile shows offline in monitoring. How do I troubleshoot?",
          "How do I recharge or deduct balance for a user?",
          "How do I stop a charge in progress?",
          "Where do I configure charging prices?",
          "How do I review a withdrawal request?",
          "How do I release a new App version?",
          "How do I issue or reload a batch of cards?",
          "I cannot find the entry for a page. What should I do?",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Platform Guide",
          "Device Integration Guide"
        ],
        "colunas": [],
        "secoes": [
          "LinkCharge",
          "Charge Operating Console — Usage Guide",
          "1. Quick start — Bring up a charging station in 5 steps",
          "Prepare basics and payment settings",
          "Create a charging station",
          "Create a charger (pile)",
          "Create guns and generate QR codes",
          "Verify and go live",
          "2. Device management",
          "3. Station monitoring",
          "4. Order management",
          "5. Reports",
          "6. User management",
          "7. Platform settings",
          "Frequently asked questions"
        ],
        "capturas": [
          "capturas/S-18.png"
        ],
        "secoesLinha": 448,
        "acoesLinha": 450
      },
      {
        "id": "S-19",
        "titulo": "Device Integration Guide",
        "linha": 458,
        "ancora": "s-19-device-integration-guide",
        "campos": [],
        "acoes": [
          "OCPP 1.6 spec",
          "OCPP 2.0.1 spec",
          "Quick start",
          "Connection closes right after open, BootNotification returns Rejected",
          "Charger cannot open the WebSocket (handshake failure / 404)",
          "Connection works but drops every ~30–60 seconds",
          "Remote stop command sent from the platform has no effect",
          "Prepaid stop triggers too early or too late",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Platform Guide",
          "Device Integration Guide",
          "OCPP 2.0.1 JSON Schema (GitHub) https://github.com/OpenChargeAlliance/OCPP-2.0.1",
          "WebSocket RFC 6455 https://datatracker.ietf.org/doc/html/rfc6455"
        ],
        "colunas": [
          "Item",
          "Value",
          "Description / Type",
          "Frame",
          "Direction",
          "Description / Action",
          "Direction",
          "Usage"
        ],
        "secoes": [
          "LinkCharge",
          "OCPP Device Integration Guide",
          "1. Quick start in 4 steps",
          "2. Connection parameters",
          "3. OCPP JSON frame format",
          "Example: OCPP 1.6 BootNotification (Device → Platform)",
          "Platform response",
          "4. OCPP 1.6 — supported messages",
          "5. OCPP 2.0.1 — supported messages",
          "6. Typical sequences",
          "Device boot sequence",
          "A full charge (OCPP 1.6)",
          "A full charge (OCPP 2.0.1)",
          "7. Platform implementation notes",
          "Platform implementation notes (for firmware engineers)",
          "8. Troubleshooting",
          "9. Official specs & references"
        ],
        "capturas": [
          "capturas/S-19.png"
        ],
        "secoesLinha": 462,
        "acoesLinha": 464,
        "colunasLinha": 466
      },
      {
        "id": "S-20",
        "titulo": "Charging Transactions",
        "linha": 474,
        "ancora": "s-20-charging-transactions",
        "campos": [
          {
            "rotulo": "Order No, Username, Email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 486
          },
          {
            "rotulo": "Select Station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 487
          },
          {
            "rotulo": "Select Pile",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 488
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 489
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 490
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 491
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 492
          }
        ],
        "acoes": [
          "Export",
          "View Detail",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "ID",
          "Order No",
          "Username",
          "Email",
          "Station",
          "Pile Code",
          "Gun Code",
          "Plate Number",
          "Electric Price",
          "Charge(kWh)",
          "Prepay Amount",
          "Charging Fee",
          "Tax",
          "Service Fee",
          "Total Amount",
          "Carbon Savings(LB)",
          "Charge Duration",
          "Current",
          "Voltage",
          "SoC(%)",
          "Start Time",
          "End Time",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-20.png"
        ],
        "secoesLinha": 478,
        "acoesLinha": 480,
        "colunasLinha": 482
      },
      {
        "id": "S-21",
        "titulo": "Search Charging Records",
        "linha": 498,
        "ancora": "s-21-search-charging-records",
        "campos": [
          {
            "rotulo": "Order No, Username, Email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 510
          },
          {
            "rotulo": "Select Station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 511
          },
          {
            "rotulo": "Select Pile",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 512
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 513
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 514
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 515
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 516
          }
        ],
        "acoes": [
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "ID",
          "Order No",
          "Username",
          "Email",
          "Station",
          "Pile Code",
          "Gun Code",
          "Plate Number",
          "Charge(kWh)",
          "Charging Fee",
          "Tax",
          "Service Fee",
          "Total Amount",
          "Discount Amount",
          "Pay Amount",
          "Carbon Savings(LB)",
          "Charge Duration",
          "Current",
          "Voltage",
          "Start Time",
          "End Time",
          "Status"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-21.png"
        ],
        "secoesLinha": 502,
        "acoesLinha": 504,
        "colunasLinha": 506
      },
      {
        "id": "S-22",
        "titulo": "Top-up Orders",
        "linha": 522,
        "ancora": "s-22-top-up-orders",
        "campos": [
          {
            "rotulo": "Recharge No, Username, Email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 534
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 535
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 536
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 537
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 538
          }
        ],
        "acoes": [
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "ID",
          "Recharge No",
          "Username",
          "Email",
          "Recharge Amount",
          "Currency",
          "Status",
          "Pay Time",
          "Create Time"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-22.png"
        ],
        "secoesLinha": 526,
        "acoesLinha": 528,
        "colunasLinha": 530
      },
      {
        "id": "S-23",
        "titulo": "Transaction Details",
        "linha": 544,
        "ancora": "s-23-transaction-details",
        "campos": [
          {
            "rotulo": "Order No, Username, Email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 556
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 557
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 558
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 559
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 560
          }
        ],
        "acoes": [
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "ID",
          "Order No",
          "Username",
          "Email",
          "Charging Fee",
          "Order Status",
          "Create Time",
          "Refund Time"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-23.png"
        ],
        "secoesLinha": 548,
        "acoesLinha": 550,
        "colunasLinha": 552
      },
      {
        "id": "S-24",
        "titulo": "Operating Revenue",
        "linha": 566,
        "ancora": "s-24-operating-revenue",
        "campos": [
          {
            "rotulo": "Enter Order No",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 578
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 579
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 580
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 581
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 3",
            "linha": 582
          }
        ],
        "acoes": [
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "ID",
          "Order No",
          "Currency",
          "Total Revenue",
          "Charging Fee",
          "Service Fee",
          "Create Time"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-24.png"
        ],
        "secoesLinha": 570,
        "acoesLinha": 572,
        "colunasLinha": 574
      },
      {
        "id": "S-25",
        "titulo": "Financial Overview",
        "linha": 588,
        "ancora": "s-25-financial-overview",
        "campos": [
          {
            "rotulo": "Last 7 Days",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 600
          },
          {
            "rotulo": "Last 30 Days",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 601
          },
          {
            "rotulo": "Last Month",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 602
          },
          {
            "rotulo": "Order No, Username, Email",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 603
          },
          {
            "rotulo": "Select Station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 604
          },
          {
            "rotulo": "Select Pile",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 605
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 606
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 607
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 608
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 609
          }
        ],
        "acoes": [
          "Export",
          "View Orders",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "Date",
          "Total Revenue",
          "Actual Revenue",
          "Charging Fee",
          "Service Fee",
          "Discount Amount",
          "Tax",
          "Charge Quantity(kWh)",
          "Charging Duration",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-25.png"
        ],
        "secoesLinha": 592,
        "acoesLinha": 594,
        "colunasLinha": 596
      },
      {
        "id": "S-26",
        "titulo": "Station Statistics",
        "linha": 615,
        "ancora": "s-26-station-statistics",
        "campos": [
          {
            "rotulo": "Select Year",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 627
          },
          {
            "rotulo": "Select Station",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 628
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 629
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 630
          }
        ],
        "acoes": [
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Charging Transactions",
          "Search Charging Records",
          "Top-up Orders",
          "Transaction Details",
          "Operating Revenue",
          "Financial Overview",
          "Station Statistics"
        ],
        "colunas": [
          "Month",
          "Station Name",
          "Gun Count",
          "Charge Quantity(kWh)",
          "Total Revenue",
          "Actual Revenue",
          "Actual Charging Fee",
          "Service Fee",
          "Tax"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-26.png"
        ],
        "secoesLinha": 619,
        "acoesLinha": 621,
        "colunasLinha": 623
      },
      {
        "id": "S-27",
        "titulo": "Users · System",
        "linha": 636,
        "ancora": "s-27-users-system",
        "campos": [
          {
            "rotulo": "Please enter username",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 648
          },
          {
            "rotulo": "Please enter phone number",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 649
          },
          {
            "rotulo": "User Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 650
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 651
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 652
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Import",
          "Export",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Users",
          "Roles",
          "Menus",
          "Dictionaries"
        ],
        "colunas": [
          "User ID",
          "Username",
          "Nickname",
          "Phone Number",
          "Status",
          "Created Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-27.png"
        ],
        "secoesLinha": 640,
        "acoesLinha": 642,
        "colunasLinha": 644
      },
      {
        "id": "S-28",
        "titulo": "Roles",
        "linha": 658,
        "ancora": "s-28-roles",
        "campos": [
          {
            "rotulo": "Please enter role name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 670
          },
          {
            "rotulo": "Please enter role key",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 671
          },
          {
            "rotulo": "Role Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 672
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 673
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 674
          },
          {
            "rotulo": "0",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 675
          },
          {
            "rotulo": "1",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 676
          },
          {
            "rotulo": "2",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 677
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 678
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 1",
            "linha": 679
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Export",
          "More",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Users",
          "Roles",
          "Menus",
          "Dictionaries"
        ],
        "colunas": [
          "Role ID",
          "Role Name",
          "Role Key",
          "Display Order",
          "Status",
          "Created Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-28.png"
        ],
        "secoesLinha": 662,
        "acoesLinha": 664,
        "colunasLinha": 666
      },
      {
        "id": "S-29",
        "titulo": "Menus",
        "linha": 685,
        "ancora": "s-29-menus",
        "campos": [
          {
            "rotulo": "Please enter menu name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 697
          },
          {
            "rotulo": "Menu Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 698
          },
          {
            "rotulo": "Menu",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Máx. Infinity",
            "linha": 699
          },
          {
            "rotulo": "Directory",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Máx. Infinity",
            "linha": 700
          },
          {
            "rotulo": "Button",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Máx. Infinity",
            "linha": 701
          }
        ],
        "acoes": [
          "Add",
          "Save Sort",
          "Expand/Collapse",
          "Edit",
          "Delete",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Users",
          "Roles",
          "Menus",
          "Dictionaries"
        ],
        "colunas": [
          "Menu Name",
          "Type",
          "Sort",
          "Permission",
          "Component",
          "Status",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-29.png"
        ],
        "secoesLinha": 689,
        "acoesLinha": 691,
        "colunasLinha": 693
      },
      {
        "id": "S-30",
        "titulo": "Dictionaries",
        "linha": 707,
        "ancora": "s-30-dictionaries",
        "campos": [
          {
            "rotulo": "Please enter dict name",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 719
          },
          {
            "rotulo": "Please enter dict type",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 720
          },
          {
            "rotulo": "Dict Status",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 721
          },
          {
            "rotulo": "Start Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 722
          },
          {
            "rotulo": "End Date",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 723
          },
          {
            "rotulo": "Select",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 724
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 4",
            "linha": 725
          }
        ],
        "acoes": [
          "Add",
          "Edit",
          "Delete",
          "Export",
          "Refresh Cache",
          "List",
          "LinkCharge",
          "Home",
          "Site Monitoring",
          "Users",
          "Roles",
          "Menus",
          "Dictionaries"
        ],
        "colunas": [
          "Dict ID",
          "Dict Name",
          "Dict Type",
          "Status",
          "Create Time",
          "Operation"
        ],
        "secoes": [
          "LinkCharge"
        ],
        "capturas": [
          "capturas/S-30.png"
        ],
        "secoesLinha": 711,
        "acoesLinha": 713,
        "colunasLinha": 715
      }
    ],
    "recorrentes": [
      "guest",
      "Reset",
      "Search"
    ],
    "lacunas": [
      {
        "texto": "O perfil de demonstração é compartilhado e somente leitura. A conexão de um equipamento, as operações OCPP e as alterações de cadastro dependem de instância de teste própria.",
        "linha": 747
      },
      {
        "texto": "Listagens e ações dependem dos registros que a demonstração disponibiliza no momento da consulta.",
        "linha": 748
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 749
      }
    ]
  }
];
