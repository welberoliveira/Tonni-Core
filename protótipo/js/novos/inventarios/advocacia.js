// Gerado de Sistemas/Analises por tools/gerar-inventarios-tonni.py.
window.TonniInventario = [
  {
    "id": "fragasoft",
    "nome": "ADVOCACIA (Fragasoft)",
    "fonte": "Sistemas/Analises/advocacia/fragasoft/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Entrada · ADVOCACIA",
        "linha": 18,
        "ancora": "p-01-entrada-advocacia",
        "campos": [
          {
            "rotulo": "Login ou Email",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Digite o login",
            "linha": 28
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Digite a senha",
            "linha": 29
          },
          {
            "rotulo": "Demo",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 30
          }
        ],
        "acoes": [
          "Português",
          "Mostrar senha",
          "Entrar",
          "Criar nova conta",
          "advocacia.fragasoft.com.br",
          "Esqueceu sua senha?"
        ],
        "colunas": [],
        "secoes": [
          "ADVOCACIA"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "S-01",
        "titulo": "Painel Principal",
        "linha": 106,
        "ancora": "s-01-painel-principal",
        "campos": [],
        "acoes": [
          "Painel de Prazos e Audiências ★ diferencial do sistema",
          "Custo da Hora do Escritório ★ diferencial do sistema",
          "Processos e Casos módulo do nicho",
          "Prazos e Audiências módulo do nicho",
          "Atendimentos e Consultas módulo do nicho",
          "Honorários e Parcelas módulo do nicho",
          "Andamento em Link para o Cliente módulo do nicho",
          "Agenda e OS padrão do sistema",
          "Clientes padrão do sistema",
          "Fornecedores padrão do sistema",
          "Funcionários padrão do sistema",
          "Anexos padrão do sistema",
          "Mapas e Rotas padrão do sistema",
          "Otimização de Rotas padrão do sistema",
          "Fechamento Mensal padrão do sistema",
          "Cobrança padrão do sistema",
          "Contas a Receber padrão do sistema",
          "Contas a Pagar padrão do sistema",
          "Controle de Caixa padrão do sistema",
          "Notas Fiscais padrão do sistema",
          "Relatórios padrão do sistema",
          "Usuários padrão do sistema",
          "Dados sensíveis padrão do sistema",
          "Suporte padrão do sistema",
          "Meus Dados padrão do sistema",
          "Configurações padrão do sistema"
        ],
        "colunas": [],
        "secoes": [
          "ADVOCACIA",
          "Painel Principal",
          "Demonstração",
          "Cobranças e Recebimentos (6 meses)",
          "Status dos Clientes",
          "Saúde da Empresa"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 110,
        "acoesLinha": 112
      },
      {
        "id": "S-02",
        "titulo": "Painel de Prazos e Audiências",
        "linha": 120,
        "ancora": "s-02-painel-de-prazos-e-audiencias",
        "campos": [
          {
            "rotulo": "p4Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Tudo o que vence, Honorário, Prazo",
            "linha": 132
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os advogados, Bruna Quintavel, Helena Dornalis",
            "linha": 133
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os processos, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 134
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os tipos, Audiência, Perícia, Prazo processual, Protocolo administrativo, Reunião com o cliente",
            "linha": 135
          },
          {
            "rotulo": "p4Cli",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os clientes, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 136
          }
        ],
        "acoes": [
          "📄 Lista em PDF",
          "Já venceu 2 R$ 900,00",
          "Vence hoje 1",
          "Em 7 dias 6 R$ 2.400,00",
          "Em 30 dias 8 R$ 5.250,00",
          "Mais adiante 0",
          "Tudo 17",
          "📲 Avisar",
          "💵 Recebido",
          "📲 Avisar a equipe",
          "✔ Cumprido"
        ],
        "colunas": [
          "O QUE VENCE",
          "RESPONSÁVEL / CLIENTE",
          "DATA",
          "SITUAÇÃO",
          "VALOR",
          "AÇÕES"
        ],
        "secoes": [
          "Painel de Prazos e Audiências",
          "Prazos e Audiências"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 124,
        "acoesLinha": 126,
        "colunasLinha": 128
      },
      {
        "id": "S-03",
        "titulo": "Custo da Hora do Escritório",
        "linha": 142,
        "ancora": "s-03-custo-da-hora-do-escritorio",
        "campos": [
          {
            "rotulo": "v_advogados",
            "tipo": "range",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 30 · Incremento 1",
            "linha": 152
          },
          {
            "rotulo": "v_horas_dia",
            "tipo": "range",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 2 · Máx. 8 · Incremento 1",
            "linha": 153
          },
          {
            "rotulo": "v_dias",
            "tipo": "range",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 18 · Máx. 23 · Incremento 1",
            "linha": 154
          },
          {
            "rotulo": "v_horas_caso",
            "tipo": "range",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 300 · Incremento 1",
            "linha": 155
          },
          {
            "rotulo": "v_inad",
            "tipo": "range",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Máx. 30 · Incremento 1",
            "linha": 156
          },
          {
            "rotulo": "c_equipe",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 157
          },
          {
            "rotulo": "c_aluguel",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 158
          },
          {
            "rotulo": "c_sistemas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 159
          },
          {
            "rotulo": "c_retirada",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 160
          },
          {
            "rotulo": "c_hora_tabela",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 161
          },
          {
            "rotulo": "c_imposto",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 162
          },
          {
            "rotulo": "c_margem",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Incremento 0.01",
            "linha": 163
          }
        ],
        "acoes": [
          "↺ Restaurar padrão",
          "Baixar resumo interno (PDF)",
          "📲 Compartilhar"
        ],
        "colunas": [],
        "secoes": [
          "Custo da Hora do Escritório",
          "O escritório"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 146,
        "acoesLinha": 148
      },
      {
        "id": "S-04",
        "titulo": "Processos e Casos",
        "linha": 169,
        "ancora": "s-04-processos-e-casos",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 181
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "HONORÁRIOS CONTRATADOS (R$)",
          "STATUS",
          "Nº DO PROCESSO",
          "ÁREA",
          "ADVOGADO(A) RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Processos e Casos"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 173,
        "acoesLinha": 175,
        "colunasLinha": 177
      },
      {
        "id": "S-05",
        "titulo": "Prazos e Audiências",
        "linha": 187,
        "ancora": "s-05-prazos-e-audiencias",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 199
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "PRAZO",
          "CLIENTE",
          "DATA FATAL",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Prazos e Audiências"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 191,
        "acoesLinha": 193,
        "colunasLinha": 195
      },
      {
        "id": "S-06",
        "titulo": "Atendimentos e Consultas",
        "linha": 205,
        "ancora": "s-06-atendimentos-e-consultas",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 217
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "ATENDIMENTO",
          "CLIENTE",
          "DIA E HORA",
          "VALOR DA CONSULTA (R$)",
          "STATUS",
          "TIPO",
          "ADVOGADO(A)",
          "AÇÕES"
        ],
        "secoes": [
          "Atendimentos e Consultas"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 209,
        "acoesLinha": 211,
        "colunasLinha": 213
      },
      {
        "id": "S-07",
        "titulo": "Honorários e Parcelas",
        "linha": 223,
        "ancora": "s-07-honorarios-e-parcelas",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 235
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "HONORÁRIO",
          "CLIENTE",
          "PERIODICIDADE",
          "VENCIMENTO",
          "VALOR (R$)",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "AÇÕES"
        ],
        "secoes": [
          "Honorários e Parcelas"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 227,
        "acoesLinha": 229,
        "colunasLinha": 231
      },
      {
        "id": "S-08",
        "titulo": "Andamento em Link para o Cliente",
        "linha": 241,
        "ancora": "s-08-andamento-em-link-para-o-cliente",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 253
          }
        ],
        "acoes": [
          "▦ QR",
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "🔗 /c/lunardel-inventario",
          "🔗 /c/urbelim-trabalhista",
          "🔗 /c/marta-locacao"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "LINK DE ACOMPANHAMENTO",
          "CÓDIGO DE ACESSO",
          "VEZES QUE O CLIENTE ABRIU",
          "STATUS",
          "PROCESSO",
          "ATUALIZADO EM",
          "AÇÕES"
        ],
        "secoes": [
          "Andamento em Link para o Cliente"
        ],
        "capturas": [
          "capturas/S-08.png"
        ],
        "secoesLinha": 245,
        "acoesLinha": 247,
        "colunasLinha": 249
      },
      {
        "id": "S-09",
        "titulo": "Agenda e OS",
        "linha": 259,
        "ancora": "s-09-agenda-e-os",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 271
          }
        ],
        "acoes": [
          "📷",
          "OS",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "TÍTULO / SERVIÇO",
          "CLIENTE",
          "DATA E HORA",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Agenda e OS"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 263,
        "acoesLinha": 265,
        "colunasLinha": 267
      },
      {
        "id": "S-10",
        "titulo": "Clientes",
        "linha": 277,
        "ancora": "s-10-clientes",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 289
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CPF/CNPJ",
          "WHATSAPP",
          "CIDADE",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Clientes"
        ],
        "capturas": [
          "capturas/S-10.png"
        ],
        "secoesLinha": 281,
        "acoesLinha": 283,
        "colunasLinha": 285
      },
      {
        "id": "S-11",
        "titulo": "Fornecedores",
        "linha": 295,
        "ancora": "s-11-fornecedores",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 307
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CNPJ/CPF",
          "WHATSAPP",
          "SEGMENTO",
          "AÇÕES"
        ],
        "secoes": [
          "Fornecedores"
        ],
        "capturas": [
          "capturas/S-11.png"
        ],
        "secoesLinha": 299,
        "acoesLinha": 301,
        "colunasLinha": 303
      },
      {
        "id": "S-12",
        "titulo": "Funcionários",
        "linha": 313,
        "ancora": "s-12-funcionarios",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 325
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "NOME",
          "FUNÇÃO",
          "CPF",
          "TELEFONE",
          "COMISSÃO (%)",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Funcionários"
        ],
        "capturas": [
          "capturas/S-12.png"
        ],
        "secoesLinha": 317,
        "acoesLinha": 319,
        "colunasLinha": 321
      },
      {
        "id": "S-13",
        "titulo": "Anexos",
        "linha": 331,
        "ancora": "s-13-anexos",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 343
          }
        ],
        "acoes": [
          "📷 Enviar arquivo/foto"
        ],
        "colunas": [
          "#",
          "ARQUIVO",
          "CAMINHO / URL",
          "ORIGEM",
          "SEQ DE ORIGEM",
          "TIPO (MIME)",
          "AÇÕES"
        ],
        "secoes": [
          "Anexos"
        ],
        "capturas": [
          "capturas/S-13.png"
        ],
        "secoesLinha": 335,
        "acoesLinha": 337,
        "colunasLinha": 339
      },
      {
        "id": "S-14",
        "titulo": "Mapas e Rotas",
        "linha": 349,
        "ancora": "s-14-mapas-e-rotas",
        "campos": [],
        "acoes": [],
        "colunas": [
          "TÍTULO",
          "CLIENTE",
          "DATA",
          "ENDEREÇO"
        ],
        "secoes": [
          "Mapas e Rotas"
        ],
        "capturas": [
          "capturas/S-14.png"
        ],
        "secoesLinha": 353,
        "colunasLinha": 355
      },
      {
        "id": "S-15",
        "titulo": "Otimização de Rotas",
        "linha": 363,
        "ancora": "s-15-otimizacao-de-rotas",
        "campos": [
          {
            "rotulo": "Data (vazio = todas as OS em aberto)",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 373
          },
          {
            "rotulo": "Origem (base)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Endereço da base",
            "linha": 374
          },
          {
            "rotulo": "Veículos",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1",
            "linha": 375
          },
          {
            "rotulo": "Provedor",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Mock (teste), Google Maps",
            "linha": 376
          },
          {
            "rotulo": "Otimizador",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · provider, heurístico",
            "linha": 377
          },
          {
            "rotulo": "Endereço da base",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 378
          },
          {
            "rotulo": "Veículos",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 379
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "password",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 380
          }
        ],
        "acoes": [
          "Planejar rota",
          "Config",
          "Mostrar senha",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [
          "Otimização de Rotas"
        ],
        "capturas": [
          "capturas/S-15.png"
        ],
        "secoesLinha": 367,
        "acoesLinha": 369
      },
      {
        "id": "S-16",
        "titulo": "Fechamento Mensal",
        "linha": 386,
        "ancora": "s-16-fechamento-mensal",
        "campos": [],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "Gerar planilha",
          "+ Novo lançamento"
        ],
        "colunas": [],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-16.png"
        ],
        "secoesLinha": 390,
        "acoesLinha": 392
      },
      {
        "id": "S-17",
        "titulo": "Cobrança",
        "linha": 400,
        "ancora": "s-17-cobranca",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 412
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "REFERÊNCIA",
          "VALOR (R$)",
          "MEIO",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Cobrança"
        ],
        "capturas": [
          "capturas/S-17.png"
        ],
        "secoesLinha": 404,
        "acoesLinha": 406,
        "colunasLinha": 408
      },
      {
        "id": "S-18",
        "titulo": "Contas a Receber",
        "linha": 418,
        "ancora": "s-18-contas-a-receber",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 430
          }
        ],
        "acoes": [
          "🤖 Régua Pix",
          "Recibo",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "💠 Cobrar Pix"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Contas a Receber"
        ],
        "capturas": [
          "capturas/S-18.png"
        ],
        "secoesLinha": 422,
        "acoesLinha": 424,
        "colunasLinha": 426
      },
      {
        "id": "S-19",
        "titulo": "Contas a Pagar",
        "linha": 436,
        "ancora": "s-19-contas-a-pagar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 448
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "FORNECEDOR",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Contas a Pagar"
        ],
        "capturas": [
          "capturas/S-19.png"
        ],
        "secoesLinha": 440,
        "acoesLinha": 442,
        "colunasLinha": 444
      },
      {
        "id": "S-20",
        "titulo": "Controle de Caixa",
        "linha": 454,
        "ancora": "s-20-controle-de-caixa",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 466
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "DATA",
          "TIPO",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "SALDO",
          "AÇÕES"
        ],
        "secoes": [
          "Controle de Caixa"
        ],
        "capturas": [
          "capturas/S-20.png"
        ],
        "secoesLinha": 458,
        "acoesLinha": 460,
        "colunasLinha": 462
      },
      {
        "id": "S-21",
        "titulo": "Notas Fiscais",
        "linha": 472,
        "ancora": "s-21-notas-fiscais",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 484
          }
        ],
        "acoes": [
          "Enviar ao contador",
          "Config. Fiscal",
          "Emissor Nacional",
          "Portal NFS-e da Prefeitura"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "TIPO",
          "NÚMERO",
          "VALOR (R$)",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Notas Fiscais"
        ],
        "capturas": [
          "capturas/S-21.png"
        ],
        "secoesLinha": 476,
        "acoesLinha": 478,
        "colunasLinha": 480
      },
      {
        "id": "S-22",
        "titulo": "Relatórios",
        "linha": 490,
        "ancora": "s-22-relatorios",
        "campos": [],
        "acoes": [
          "Contas a Receber em aberto Imprimir",
          "PDF",
          "Contas a Pagar em aberto Imprimir",
          "PDF",
          "Recebimentos realizados Imprimir",
          "PDF",
          "Fluxo de Caixa Imprimir",
          "PDF",
          "Agenda e OS Imprimir",
          "PDF",
          "Relação de Clientes Imprimir",
          "PDF"
        ],
        "colunas": [],
        "secoes": [
          "Relatórios"
        ],
        "capturas": [
          "capturas/S-22.png"
        ],
        "secoesLinha": 494,
        "acoesLinha": 496
      },
      {
        "id": "S-23",
        "titulo": "Usuários",
        "linha": 504,
        "ancora": "s-23-usuarios",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 516
          }
        ],
        "acoes": [
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "NOME",
          "LOGIN",
          "E-MAIL",
          "PAPEL DE ACESSO",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Usuários"
        ],
        "capturas": [
          "capturas/S-23.png"
        ],
        "secoesLinha": 508,
        "acoesLinha": 510,
        "colunasLinha": 512
      },
      {
        "id": "S-24",
        "titulo": "Dados sensíveis",
        "linha": 522,
        "ancora": "s-24-dados-sensiveis",
        "campos": [],
        "acoes": [
          "🔓 Liberar"
        ],
        "colunas": [],
        "secoes": [
          "Dados sensíveis"
        ],
        "capturas": [
          "capturas/S-24.png"
        ],
        "secoesLinha": 526,
        "acoesLinha": 528
      },
      {
        "id": "S-25",
        "titulo": "Suporte",
        "linha": 536,
        "ancora": "s-25-suporte",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 546
          }
        ],
        "acoes": [
          "📕 Tutorial (PDF)",
          "+ Novo chamado"
        ],
        "colunas": [],
        "secoes": [
          "Suporte"
        ],
        "capturas": [
          "capturas/S-25.png"
        ],
        "secoesLinha": 540,
        "acoesLinha": 542
      },
      {
        "id": "S-26",
        "titulo": "Meus Dados",
        "linha": 552,
        "ancora": "s-26-meus-dados",
        "campos": [],
        "acoes": [
          "🖼️ Pôr o logo"
        ],
        "colunas": [],
        "secoes": [
          "Meus Dados",
          "Dados da conta"
        ],
        "capturas": [
          "capturas/S-26.png"
        ],
        "secoesLinha": 556,
        "acoesLinha": 558
      },
      {
        "id": "S-27",
        "titulo": "Minha assinatura",
        "linha": 566,
        "ancora": "s-27-minha-assinatura",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Minha assinatura"
        ],
        "capturas": [
          "capturas/S-27.png"
        ],
        "secoesLinha": 570
      },
      {
        "id": "S-28",
        "titulo": "Configurações",
        "linha": 578,
        "ancora": "s-28-configuracoes",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 590
          },
          {
            "rotulo": "Chave Pix (recebimentos)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · CPF, CNPJ, e-mail ou celular",
            "linha": 591
          },
          {
            "rotulo": "Dados bancários (depósito)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · banco · agência · conta",
            "linha": 592
          },
          {
            "rotulo": "Validade do orçamento (dias)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 7",
            "linha": 593
          },
          {
            "rotulo": "🤖 Régua de cobrança automática",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 594
          },
          {
            "rotulo": "WhatsApp de avisos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · (62) 99999-0000",
            "linha": 595
          },
          {
            "rotulo": "E-mail p/ orçamentos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · contato@suaempresa.com.br",
            "linha": 596
          }
        ],
        "acoes": [
          "Criar variáveis padrão",
          "✉️ E-mail próprio",
          "🧩 Menu",
          "Editar",
          "🗑️"
        ],
        "colunas": [
          "#",
          "VARIÁVEL",
          "VALOR",
          "DESCRIÇÃO",
          "AÇÕES"
        ],
        "secoes": [
          "Configurações"
        ],
        "capturas": [
          "capturas/S-28.png"
        ],
        "secoesLinha": 582,
        "acoesLinha": 584,
        "colunasLinha": 586
      },
      {
        "id": "S-29",
        "titulo": "Processos e Casos · + Novo",
        "linha": 602,
        "ancora": "s-29-processos-e-casos-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 614
          },
          {
            "rotulo": "Caso (ex.: Revisão de aluguel — Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 615
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 616
          },
          {
            "rotulo": "Objeto (resumo, sem detalhe sigiloso)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 617
          },
          {
            "rotulo": "Contratado em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 618
          },
          {
            "rotulo": "Honorários contratados (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 619
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Ativo, Suspenso, Arquivado, Encerrado",
            "linha": 620
          },
          {
            "rotulo": "Nº do processo (numeração do CNJ)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 621
          },
          {
            "rotulo": "Área",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Cível, Família e sucessões, Trabalhista, Previdenciário, Consumidor, Tributário, Criminal, Empresarial, Imobiliário, Administrativo",
            "linha": 622
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Judicial, Administrativo, Consultivo / contrato, Extrajudicial (cartório, acordo)",
            "linha": 623
          },
          {
            "rotulo": "Vara, comarca ou órgão",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 624
          },
          {
            "rotulo": "Tribunal",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · TJGO, TRT da 18ª Região, TRF da 1ª Região, Juizado especial, STJ, STF, TST, INSS (administrativo), Outro",
            "linha": 625
          },
          {
            "rotulo": "Seu cliente é",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Autor / requerente, Réu / requerido, Terceiro interessado",
            "linha": 626
          },
          {
            "rotulo": "Parte contrária",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 627
          },
          {
            "rotulo": "Fase",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Análise / antes de entrar, Inicial distribuída, Citação / contestação, Instrução / audiência, Sentença, Recurso, Cumprimento de sentença / execução, Acordo, Arquivado",
            "linha": 628
          },
          {
            "rotulo": "Valor da causa (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 629
          },
          {
            "rotulo": "Advogado(a) responsável",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 630
          },
          {
            "rotulo": "Honorários combinados",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Fixo, Êxito (%), Fixo + êxito, Mensal (assessoria), Por ato, Sem cobrança",
            "linha": 631
          },
          {
            "rotulo": "Êxito (%)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 632
          },
          {
            "rotulo": "Nº da pasta",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 633
          },
          {
            "rotulo": "Relato do caso e estratégia (sigiloso — só o responsável e quem ele liberar)",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 634
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 635
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "HONORÁRIOS CONTRATADOS (R$)",
          "STATUS",
          "Nº DO PROCESSO",
          "ÁREA",
          "ADVOGADO(A) RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Processos e Casos",
          "Novo — Processos e Casos"
        ],
        "capturas": [
          "capturas/S-29.png"
        ],
        "secoesLinha": 606,
        "acoesLinha": 608,
        "colunasLinha": 610
      },
      {
        "id": "S-30",
        "titulo": "Prazos e Audiências · + Novo",
        "linha": 641,
        "ancora": "s-30-prazos-e-audiencias-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 653
          },
          {
            "rotulo": "Prazo (ex.: Contestação — caso Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 654
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 655
          },
          {
            "rotulo": "Data fatal *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 656
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pendente, Concluído, Cancelado",
            "linha": 657
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 658
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Prazo processual, Audiência, Perícia, Sustentação oral, Reunião com o cliente, Protocolo administrativo, Diligência",
            "linha": 659
          },
          {
            "rotulo": "O que tem de ser feito (ex.: contestação)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 660
          },
          {
            "rotulo": "Como chegou a intimação",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · DJEN (Diário de Justiça Eletrônico Nacional), Domicílio Judicial Eletrônico, Pessoal / oficial de justiça, Em audiência, Outro",
            "linha": 661
          },
          {
            "rotulo": "Disponibilizado no diário em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 662
          },
          {
            "rotulo": "Publicação ou intimação em (no DJEN, a publicação é o dia útil seguinte à disponibilização)",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 663
          },
          {
            "rotulo": "Prazo (dias) — a contagem e a data fatal são conferidas pelo(a) advogado(a)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 664
          },
          {
            "rotulo": "Contagem",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Dias úteis, Dias corridos",
            "linha": 665
          },
          {
            "rotulo": "Hora e local (audiência)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 666
          },
          {
            "rotulo": "Responsável",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 667
          },
          {
            "rotulo": "Conferido por (segunda conferência)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 668
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 669
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "PRAZO",
          "CLIENTE",
          "DATA FATAL",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Prazos e Audiências",
          "Novo — Prazos e Audiências"
        ],
        "capturas": [
          "capturas/S-30.png"
        ],
        "secoesLinha": 645,
        "acoesLinha": 647,
        "colunasLinha": 649
      },
      {
        "id": "S-31",
        "titulo": "Atendimentos e Consultas · + Novo",
        "linha": 675,
        "ancora": "s-31-atendimentos-e-consultas-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 687
          },
          {
            "rotulo": "Atendimento (ex.: Primeira consulta — Sr. Otávio) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 688
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 689
          },
          {
            "rotulo": "Dia e hora *",
            "tipo": "datetime-local",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 690
          },
          {
            "rotulo": "Nº do recibo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 691
          },
          {
            "rotulo": "Valor da consulta (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 692
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Agendado, Confirmado, Concluído, Faltou, Remarcado, Cancelado",
            "linha": 693
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Primeira consulta, Retorno, Reunião de andamento, Assinatura de contrato e procuração, Atendimento on-line",
            "linha": 694
          },
          {
            "rotulo": "Processo (se já existe)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 695
          },
          {
            "rotulo": "Advogado(a)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 696
          },
          {
            "rotulo": "Como",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Presencial, Vídeo, Telefone",
            "linha": 697
          },
          {
            "rotulo": "Como chegou",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Indicação, Já é cliente, Busca na internet, Redes sociais, Outro",
            "linha": 698
          },
          {
            "rotulo": "Resultado",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Contratou, Vai pensar, Não é caso, Encaminhado a colega",
            "linha": 699
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 700
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "ATENDIMENTO",
          "CLIENTE",
          "DIA E HORA",
          "VALOR DA CONSULTA (R$)",
          "STATUS",
          "TIPO",
          "ADVOGADO(A)",
          "AÇÕES"
        ],
        "secoes": [
          "Atendimentos e Consultas",
          "Novo — Atendimentos e Consultas"
        ],
        "capturas": [
          "capturas/S-31.png"
        ],
        "secoesLinha": 679,
        "acoesLinha": 681,
        "colunasLinha": 683
      },
      {
        "id": "S-32",
        "titulo": "Honorários e Parcelas · + Novo",
        "linha": 706,
        "ancora": "s-32-honorarios-e-parcelas-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 718
          },
          {
            "rotulo": "Honorário (ex.: Parcela 2/6 — caso Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 719
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 720
          },
          {
            "rotulo": "Periodicidade",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Mensal, Trimestral, Semestral, Anual",
            "linha": 721
          },
          {
            "rotulo": "Vencimento *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 722
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 723
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Em dia, Vencida, Cancelada",
            "linha": 724
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 725
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Parcela de honorário fixo, Mensalidade de assessoria, Honorário de êxito, Reembolso de custas, Honorário de sucumbência",
            "linha": 726
          },
          {
            "rotulo": "Parcela nº",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 727
          },
          {
            "rotulo": "De quantas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 728
          },
          {
            "rotulo": "Forma de pagamento",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pix, Cartão recorrente, Boleto, Dinheiro, Débito automático",
            "linha": 729
          },
          {
            "rotulo": "Nº do contrato de honorários",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 730
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 731
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "HONORÁRIO",
          "CLIENTE",
          "PERIODICIDADE",
          "VENCIMENTO",
          "VALOR (R$)",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "AÇÕES"
        ],
        "secoes": [
          "Honorários e Parcelas",
          "Novo — Honorários e Parcelas"
        ],
        "capturas": [
          "capturas/S-32.png"
        ],
        "secoesLinha": 710,
        "acoesLinha": 712,
        "colunasLinha": 714
      },
      {
        "id": "S-33",
        "titulo": "Andamento em Link para o Cliente · + Novo",
        "linha": 737,
        "ancora": "s-33-andamento-em-link-para-o-cliente-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 749
          },
          {
            "rotulo": "Caso (como o cliente conhece) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 750
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 751
          },
          {
            "rotulo": "Link de acompanhamento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 752
          },
          {
            "rotulo": "Código de acesso",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 753
          },
          {
            "rotulo": "Vezes que o cliente abriu",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 754
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Ativo, Desativado",
            "linha": 755
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 756
          },
          {
            "rotulo": "Resumo do andamento em linguagem simples",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 757
          },
          {
            "rotulo": "Atualizado em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 758
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 759
          }
        ],
        "acoes": [
          "▦ QR",
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar",
          "🔗 /c/lunardel-inventario",
          "🔗 /c/urbelim-trabalhista",
          "🔗 /c/marta-locacao"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "LINK DE ACOMPANHAMENTO",
          "CÓDIGO DE ACESSO",
          "VEZES QUE O CLIENTE ABRIU",
          "STATUS",
          "PROCESSO",
          "ATUALIZADO EM",
          "AÇÕES"
        ],
        "secoes": [
          "Andamento em Link para o Cliente",
          "Novo — Andamento em Link para o Cliente"
        ],
        "capturas": [
          "capturas/S-33.png"
        ],
        "secoesLinha": 741,
        "acoesLinha": 743,
        "colunasLinha": 745
      },
      {
        "id": "S-34",
        "titulo": "Agenda e OS · + Novo",
        "linha": 765,
        "ancora": "s-34-agenda-e-os-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 777
          },
          {
            "rotulo": "Título / Serviço *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 778
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 779
          },
          {
            "rotulo": "Data e Hora *",
            "tipo": "datetime-local",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 780
          },
          {
            "rotulo": "Endereço do atendimento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 781
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Agendada, Em execução, Concluída, Cancelada",
            "linha": 782
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 783
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 784
          }
        ],
        "acoes": [
          "📷",
          "OS",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "TÍTULO / SERVIÇO",
          "CLIENTE",
          "DATA E HORA",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Agenda e OS",
          "Novo — Agenda e OS"
        ],
        "capturas": [
          "capturas/S-34.png"
        ],
        "secoesLinha": 769,
        "acoesLinha": 771,
        "colunasLinha": 773
      },
      {
        "id": "S-35",
        "titulo": "Clientes · + Novo",
        "linha": 790,
        "ancora": "s-35-clientes-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 802
          },
          {
            "rotulo": "Nome / Razão Social *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 803
          },
          {
            "rotulo": "CPF/CNPJ",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 804
          },
          {
            "rotulo": "RG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 805
          },
          {
            "rotulo": "Inscrição Estadual",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 806
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 807
          },
          {
            "rotulo": "Celular / Telefone",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 808
          },
          {
            "rotulo": "E-mail",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 809
          },
          {
            "rotulo": "CEP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 810
          },
          {
            "rotulo": "Logradouro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 811
          },
          {
            "rotulo": "Número",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 812
          },
          {
            "rotulo": "Bairro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 813
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 814
          },
          {
            "rotulo": "UF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 815
          },
          {
            "rotulo": "Ativo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 1, 0",
            "linha": 816
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CPF/CNPJ",
          "WHATSAPP",
          "CIDADE",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Clientes",
          "Novo — Clientes"
        ],
        "capturas": [
          "capturas/S-35.png"
        ],
        "secoesLinha": 794,
        "acoesLinha": 796,
        "colunasLinha": 798
      },
      {
        "id": "S-36",
        "titulo": "Fornecedores · + Novo",
        "linha": 822,
        "ancora": "s-36-fornecedores-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 834
          },
          {
            "rotulo": "Nome / Razão Social *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 835
          },
          {
            "rotulo": "CNPJ/CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 836
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 837
          },
          {
            "rotulo": "Segmento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 838
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 839
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CNPJ/CPF",
          "WHATSAPP",
          "SEGMENTO",
          "AÇÕES"
        ],
        "secoes": [
          "Fornecedores",
          "Novo — Fornecedores"
        ],
        "capturas": [
          "capturas/S-36.png"
        ],
        "secoesLinha": 826,
        "acoesLinha": 828,
        "colunasLinha": 830
      },
      {
        "id": "S-37",
        "titulo": "Funcionários · + Novo",
        "linha": 845,
        "ancora": "s-37-funcionarios-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 857
          },
          {
            "rotulo": "Nome *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 858
          },
          {
            "rotulo": "Função (escolha na lista ou digite a sua)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, advogado(a) sócio(a), advogado(a) associado(a), estagiário(a) de Direito, assistente jurídico, secretária, advogado(a) correspondente, atendente, recepção, vendedor, motorista, auxiliar, gerente, financeiro, limpeza, outro, ✎ outra (digitar)",
            "linha": 859
          },
          {
            "rotulo": "CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 860
          },
          {
            "rotulo": "RG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 861
          },
          {
            "rotulo": "Telefone",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 862
          },
          {
            "rotulo": "E-mail",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 863
          },
          {
            "rotulo": "CEP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 864
          },
          {
            "rotulo": "Endereço",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 865
          },
          {
            "rotulo": "Bairro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 866
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 867
          },
          {
            "rotulo": "UF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 868
          },
          {
            "rotulo": "Comissão (%)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 869
          },
          {
            "rotulo": "Ativo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 1, 0",
            "linha": 870
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME",
          "FUNÇÃO",
          "CPF",
          "TELEFONE",
          "COMISSÃO (%)",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Funcionários",
          "Novo — Funcionários"
        ],
        "capturas": [
          "capturas/S-37.png"
        ],
        "secoesLinha": 849,
        "acoesLinha": 851,
        "colunasLinha": 853
      },
      {
        "id": "S-38",
        "titulo": "Anexos · + Novo",
        "linha": 876,
        "ancora": "s-38-anexos-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 888
          },
          {
            "rotulo": "Arquivo *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 889
          },
          {
            "rotulo": "Caminho / URL *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 890
          },
          {
            "rotulo": "Origem",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Clientes, Agenda e OS, Contas a Receber, Contas a Pagar, Notas Fiscais",
            "linha": 891
          },
          {
            "rotulo": "Seq de origem *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 892
          },
          {
            "rotulo": "Tipo (MIME)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 893
          }
        ],
        "acoes": [
          "📷 Enviar arquivo/foto",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "ARQUIVO",
          "CAMINHO / URL",
          "ORIGEM",
          "SEQ DE ORIGEM",
          "TIPO (MIME)",
          "AÇÕES"
        ],
        "secoes": [
          "Anexos",
          "Novo — Anexos"
        ],
        "capturas": [
          "capturas/S-38.png"
        ],
        "secoesLinha": 880,
        "acoesLinha": 882,
        "colunasLinha": 884
      },
      {
        "id": "S-39",
        "titulo": "Cobrança · + Novo",
        "linha": 899,
        "ancora": "s-39-cobranca-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 911
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 912
          },
          {
            "rotulo": "Referência",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 913
          },
          {
            "rotulo": "Valor (R$) *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento 0.01",
            "linha": 914
          },
          {
            "rotulo": "Meio",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · pix, boleto, cartao",
            "linha": 915
          },
          {
            "rotulo": "Vencimento",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 916
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pendente, Pago, Cancelado",
            "linha": 917
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "REFERÊNCIA",
          "VALOR (R$)",
          "MEIO",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Cobrança",
          "Novo — Cobrança"
        ],
        "capturas": [
          "capturas/S-39.png"
        ],
        "secoesLinha": 903,
        "acoesLinha": 905,
        "colunasLinha": 907
      },
      {
        "id": "S-40",
        "titulo": "Contas a Receber · + Novo",
        "linha": 923,
        "ancora": "s-40-contas-a-receber-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 935
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 936
          },
          {
            "rotulo": "Descrição *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 937
          },
          {
            "rotulo": "Valor (R$) *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento 0.01",
            "linha": 938
          },
          {
            "rotulo": "Vencimento *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 939
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Aberto, Recebido, Cancelado",
            "linha": 940
          }
        ],
        "acoes": [
          "🤖 Régua Pix",
          "Recibo",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "💠 Cobrar Pix",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Contas a Receber",
          "Novo — Contas a Receber"
        ],
        "capturas": [
          "capturas/S-40.png"
        ],
        "secoesLinha": 927,
        "acoesLinha": 929,
        "colunasLinha": 931
      },
      {
        "id": "S-41",
        "titulo": "Contas a Pagar · + Novo",
        "linha": 946,
        "ancora": "s-41-contas-a-pagar-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 958
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Certificadora digital parceira, Correspondente em outra comarca",
            "linha": 959
          },
          {
            "rotulo": "Descrição *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 960
          },
          {
            "rotulo": "Valor (R$) *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento 0.01",
            "linha": 961
          },
          {
            "rotulo": "Vencimento *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 962
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Aberto, Pago, Cancelado",
            "linha": 963
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "FORNECEDOR",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "VENCIMENTO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Contas a Pagar",
          "Novo — Contas a Pagar"
        ],
        "capturas": [
          "capturas/S-41.png"
        ],
        "secoesLinha": 950,
        "acoesLinha": 952,
        "colunasLinha": 954
      },
      {
        "id": "S-42",
        "titulo": "Controle de Caixa · + Novo",
        "linha": 969,
        "ancora": "s-42-controle-de-caixa-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 981
          },
          {
            "rotulo": "Data *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 982
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Entrada, Saída, Sangria",
            "linha": 983
          },
          {
            "rotulo": "Descrição *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 984
          },
          {
            "rotulo": "Valor (R$) *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento 0.01",
            "linha": 985
          },
          {
            "rotulo": "Cliente (entrada)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 986
          },
          {
            "rotulo": "Fornecedor (saída)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Certificadora digital parceira, Correspondente em outra comarca",
            "linha": 987
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "DATA",
          "TIPO",
          "DESCRIÇÃO",
          "VALOR (R$)",
          "SALDO",
          "AÇÕES"
        ],
        "secoes": [
          "Controle de Caixa",
          "Novo — Controle de Caixa"
        ],
        "capturas": [
          "capturas/S-42.png"
        ],
        "secoesLinha": 973,
        "acoesLinha": 975,
        "colunasLinha": 977
      },
      {
        "id": "S-43",
        "titulo": "Notas Fiscais · + Novo",
        "linha": 993,
        "ancora": "s-43-notas-fiscais-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1005
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1006
          },
          {
            "rotulo": "Tipo *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · nfse, nfe, nfce, fatura",
            "linha": 1007
          },
          {
            "rotulo": "Número",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1008
          },
          {
            "rotulo": "Valor (R$) *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento 0.01",
            "linha": 1009
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pendente, emitida, Cancelada, erro",
            "linha": 1010
          }
        ],
        "acoes": [
          "Enviar ao contador",
          "Config. Fiscal",
          "Emissor Nacional",
          "Portal NFS-e da Prefeitura",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "TIPO",
          "NÚMERO",
          "VALOR (R$)",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Notas Fiscais",
          "Novo — Notas Fiscais"
        ],
        "capturas": [
          "capturas/S-43.png"
        ],
        "secoesLinha": 997,
        "acoesLinha": 999,
        "colunasLinha": 1001
      },
      {
        "id": "S-44",
        "titulo": "Usuários · + Novo",
        "linha": 1016,
        "ancora": "s-44-usuarios-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1028
          },
          {
            "rotulo": "Nome *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1029
          },
          {
            "rotulo": "Login *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1030
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "password",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1031
          },
          {
            "rotulo": "E-mail",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1032
          },
          {
            "rotulo": "Papel de acesso",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · dono, gerente, financeiro, operador",
            "linha": 1033
          },
          {
            "rotulo": "Ativo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 1, 0",
            "linha": 1034
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Mostrar senha",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME",
          "LOGIN",
          "E-MAIL",
          "PAPEL DE ACESSO",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Usuários",
          "Novo — Usuários"
        ],
        "capturas": [
          "capturas/S-44.png"
        ],
        "secoesLinha": 1020,
        "acoesLinha": 1022,
        "colunasLinha": 1024
      },
      {
        "id": "S-45",
        "titulo": "Configurações · + Novo",
        "linha": 1040,
        "ancora": "s-45-configuracoes-novo",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1052
          },
          {
            "rotulo": "Chave Pix (recebimentos)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · CPF, CNPJ, e-mail ou celular",
            "linha": 1053
          },
          {
            "rotulo": "Dados bancários (depósito)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · banco · agência · conta",
            "linha": 1054
          },
          {
            "rotulo": "Validade do orçamento (dias)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 7",
            "linha": 1055
          },
          {
            "rotulo": "🤖 Régua de cobrança automática",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1056
          },
          {
            "rotulo": "WhatsApp de avisos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · (62) 99999-0000",
            "linha": 1057
          },
          {
            "rotulo": "E-mail p/ orçamentos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · contato@suaempresa.com.br",
            "linha": 1058
          },
          {
            "rotulo": "Variável *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1059
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1060
          },
          {
            "rotulo": "Descrição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1061
          }
        ],
        "acoes": [
          "Criar variáveis padrão",
          "✉️ E-mail próprio",
          "🧩 Menu",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "VARIÁVEL",
          "VALOR",
          "DESCRIÇÃO",
          "AÇÕES"
        ],
        "secoes": [
          "Configurações",
          "Novo — Configurações"
        ],
        "capturas": [
          "capturas/S-45.png"
        ],
        "secoesLinha": 1044,
        "acoesLinha": 1046,
        "colunasLinha": 1048
      },
      {
        "id": "S-46",
        "titulo": "Processos e Casos · Editar",
        "linha": 1067,
        "ancora": "s-46-processos-e-casos-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1079
          },
          {
            "rotulo": "Caso (ex.: Revisão de aluguel — Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1080
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1081
          },
          {
            "rotulo": "Objeto (resumo, sem detalhe sigiloso)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1082
          },
          {
            "rotulo": "Contratado em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1083
          },
          {
            "rotulo": "Honorários contratados (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1084
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Ativo, Suspenso, Arquivado, Encerrado",
            "linha": 1085
          },
          {
            "rotulo": "Nº do processo (numeração do CNJ)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1086
          },
          {
            "rotulo": "Área",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Cível, Família e sucessões, Trabalhista, Previdenciário, Consumidor, Tributário, Criminal, Empresarial, Imobiliário, Administrativo",
            "linha": 1087
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Judicial, Administrativo, Consultivo / contrato, Extrajudicial (cartório, acordo)",
            "linha": 1088
          },
          {
            "rotulo": "Vara, comarca ou órgão",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1089
          },
          {
            "rotulo": "Tribunal",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · TJGO, TRT da 18ª Região, TRF da 1ª Região, Juizado especial, STJ, STF, TST, INSS (administrativo), Outro",
            "linha": 1090
          },
          {
            "rotulo": "Seu cliente é",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Autor / requerente, Réu / requerido, Terceiro interessado",
            "linha": 1091
          },
          {
            "rotulo": "Parte contrária",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1092
          },
          {
            "rotulo": "Fase",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Análise / antes de entrar, Inicial distribuída, Citação / contestação, Instrução / audiência, Sentença, Recurso, Cumprimento de sentença / execução, Acordo, Arquivado",
            "linha": 1093
          },
          {
            "rotulo": "Valor da causa (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1094
          },
          {
            "rotulo": "Advogado(a) responsável",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 1095
          },
          {
            "rotulo": "Honorários combinados",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Fixo, Êxito (%), Fixo + êxito, Mensal (assessoria), Por ato, Sem cobrança",
            "linha": 1096
          },
          {
            "rotulo": "Êxito (%)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1097
          },
          {
            "rotulo": "Nº da pasta",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1098
          },
          {
            "rotulo": "Relato do caso e estratégia (sigiloso — só o responsável e quem ele liberar)",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1099
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1100
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "HONORÁRIOS CONTRATADOS (R$)",
          "STATUS",
          "Nº DO PROCESSO",
          "ÁREA",
          "ADVOGADO(A) RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Processos e Casos",
          "Editar — Processos e Casos"
        ],
        "capturas": [
          "capturas/S-46.png"
        ],
        "secoesLinha": 1071,
        "acoesLinha": 1073,
        "colunasLinha": 1075
      },
      {
        "id": "S-47",
        "titulo": "Prazos e Audiências · Editar",
        "linha": 1106,
        "ancora": "s-47-prazos-e-audiencias-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1118
          },
          {
            "rotulo": "Prazo (ex.: Contestação — caso Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1119
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1120
          },
          {
            "rotulo": "Data fatal *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1121
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pendente, Concluído, Cancelado",
            "linha": 1122
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 1123
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Prazo processual, Audiência, Perícia, Sustentação oral, Reunião com o cliente, Protocolo administrativo, Diligência",
            "linha": 1124
          },
          {
            "rotulo": "O que tem de ser feito (ex.: contestação)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1125
          },
          {
            "rotulo": "Como chegou a intimação",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · DJEN (Diário de Justiça Eletrônico Nacional), Domicílio Judicial Eletrônico, Pessoal / oficial de justiça, Em audiência, Outro",
            "linha": 1126
          },
          {
            "rotulo": "Disponibilizado no diário em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1127
          },
          {
            "rotulo": "Publicação ou intimação em (no DJEN, a publicação é o dia útil seguinte à disponibilização)",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1128
          },
          {
            "rotulo": "Prazo (dias) — a contagem e a data fatal são conferidas pelo(a) advogado(a)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1129
          },
          {
            "rotulo": "Contagem",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Dias úteis, Dias corridos",
            "linha": 1130
          },
          {
            "rotulo": "Hora e local (audiência)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1131
          },
          {
            "rotulo": "Responsável",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 1132
          },
          {
            "rotulo": "Conferido por (segunda conferência)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1133
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1134
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "PRAZO",
          "CLIENTE",
          "DATA FATAL",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "RESPONSÁVEL",
          "AÇÕES"
        ],
        "secoes": [
          "Prazos e Audiências",
          "Editar — Prazos e Audiências"
        ],
        "capturas": [
          "capturas/S-47.png"
        ],
        "secoesLinha": 1110,
        "acoesLinha": 1112,
        "colunasLinha": 1114
      },
      {
        "id": "S-48",
        "titulo": "Atendimentos e Consultas · Editar",
        "linha": 1140,
        "ancora": "s-48-atendimentos-e-consultas-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1152
          },
          {
            "rotulo": "Atendimento (ex.: Primeira consulta — Sr. Otávio) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1153
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1154
          },
          {
            "rotulo": "Dia e hora *",
            "tipo": "datetime-local",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1155
          },
          {
            "rotulo": "Nº do recibo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1156
          },
          {
            "rotulo": "Valor da consulta (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1157
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Agendado, Confirmado, Concluído, Faltou, Remarcado, Cancelado",
            "linha": 1158
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Primeira consulta, Retorno, Reunião de andamento, Assinatura de contrato e procuração, Atendimento on-line",
            "linha": 1159
          },
          {
            "rotulo": "Processo (se já existe)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 1160
          },
          {
            "rotulo": "Advogado(a)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Bruna Quintavel, Caio Valmerim, Helena Dornalis, Neusa Jasmerol",
            "linha": 1161
          },
          {
            "rotulo": "Como",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Presencial, Vídeo, Telefone",
            "linha": 1162
          },
          {
            "rotulo": "Como chegou",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Indicação, Já é cliente, Busca na internet, Redes sociais, Outro",
            "linha": 1163
          },
          {
            "rotulo": "Resultado",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Contratou, Vai pensar, Não é caso, Encaminhado a colega",
            "linha": 1164
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1165
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "ATENDIMENTO",
          "CLIENTE",
          "DIA E HORA",
          "VALOR DA CONSULTA (R$)",
          "STATUS",
          "TIPO",
          "ADVOGADO(A)",
          "AÇÕES"
        ],
        "secoes": [
          "Atendimentos e Consultas",
          "Editar — Atendimentos e Consultas"
        ],
        "capturas": [
          "capturas/S-48.png"
        ],
        "secoesLinha": 1144,
        "acoesLinha": 1146,
        "colunasLinha": 1148
      },
      {
        "id": "S-49",
        "titulo": "Honorários e Parcelas · Editar",
        "linha": 1171,
        "ancora": "s-49-honorarios-e-parcelas-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1183
          },
          {
            "rotulo": "Honorário (ex.: Parcela 2/6 — caso Marta) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1184
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1185
          },
          {
            "rotulo": "Periodicidade",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Mensal, Trimestral, Semestral, Anual",
            "linha": 1186
          },
          {
            "rotulo": "Vencimento *",
            "tipo": "date",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1187
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1188
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Em dia, Vencida, Cancelada",
            "linha": 1189
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 1190
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Parcela de honorário fixo, Mensalidade de assessoria, Honorário de êxito, Reembolso de custas, Honorário de sucumbência",
            "linha": 1191
          },
          {
            "rotulo": "Parcela nº",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1192
          },
          {
            "rotulo": "De quantas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1193
          },
          {
            "rotulo": "Forma de pagamento",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Pix, Cartão recorrente, Boleto, Dinheiro, Débito automático",
            "linha": 1194
          },
          {
            "rotulo": "Nº do contrato de honorários",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1195
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1196
          }
        ],
        "acoes": [
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Emitir NFS-e",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "HONORÁRIO",
          "CLIENTE",
          "PERIODICIDADE",
          "VENCIMENTO",
          "VALOR (R$)",
          "STATUS",
          "PROCESSO",
          "TIPO",
          "AÇÕES"
        ],
        "secoes": [
          "Honorários e Parcelas",
          "Editar — Honorários e Parcelas"
        ],
        "capturas": [
          "capturas/S-49.png"
        ],
        "secoesLinha": 1175,
        "acoesLinha": 1177,
        "colunasLinha": 1179
      },
      {
        "id": "S-50",
        "titulo": "Andamento em Link para o Cliente · Editar",
        "linha": 1202,
        "ancora": "s-50-andamento-em-link-para-o-cliente-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1214
          },
          {
            "rotulo": "Caso (como o cliente conhece) *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1215
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1216
          },
          {
            "rotulo": "Link de acompanhamento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1217
          },
          {
            "rotulo": "Código de acesso",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1218
          },
          {
            "rotulo": "Vezes que o cliente abriu",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1219
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Ativo, Desativado",
            "linha": 1220
          },
          {
            "rotulo": "Processo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — escolha —, Ação de cobrança — Otávio, Assessoria trabalhista mensal — Transportes Urbelim, Cobrança de frete — Transportes Urbelim, Divórcio consensual — Paula Jasmerol, Inventário extrajudicial — Espólio de Joaquim Lunardel, Reclamação trabalhista — Sérgio Mirvaldo, Reclamação trabalhista — Transportes Urbelim (reclamada), Revisão de alimentos — Otávio, Revisão de contrato de locação — Marta",
            "linha": 1221
          },
          {
            "rotulo": "Resumo do andamento em linguagem simples",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1222
          },
          {
            "rotulo": "Atualizado em",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1223
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1224
          }
        ],
        "acoes": [
          "▦ QR",
          "Imprimir",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar",
          "🔗 /c/lunardel-inventario",
          "🔗 /c/urbelim-trabalhista",
          "🔗 /c/marta-locacao"
        ],
        "colunas": [
          "#",
          "CASO",
          "CLIENTE",
          "LINK DE ACOMPANHAMENTO",
          "CÓDIGO DE ACESSO",
          "VEZES QUE O CLIENTE ABRIU",
          "STATUS",
          "PROCESSO",
          "ATUALIZADO EM",
          "AÇÕES"
        ],
        "secoes": [
          "Andamento em Link para o Cliente",
          "Editar — Andamento em Link para o Cliente"
        ],
        "capturas": [
          "capturas/S-50.png"
        ],
        "secoesLinha": 1206,
        "acoesLinha": 1208,
        "colunasLinha": 1210
      },
      {
        "id": "S-51",
        "titulo": "Agenda e OS · Editar",
        "linha": 1230,
        "ancora": "s-51-agenda-e-os-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1242
          },
          {
            "rotulo": "Título / Serviço *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1243
          },
          {
            "rotulo": "Cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · —, Adriana Quintavel, Ana Tarvelim, Bruno Quiraboa, Daniel Bravalis, Eduarda Sardelim, Espólio de Joaquim Lunardel, Gabriela Valmerim, Isabela Quiraboa, João Dornalis, Juliana Brenzola, Leonardo Sardelim, Luciana Mirvaldo, Márcio Tarvelim, Marina Corvelim, Marta Quiraboa, Olívia Lunardel, Otávio Brenzola, Paulo Brenzola, Roberto Urbelim, Sérgio Jasmerol, Thiago Quintavel, Transportes Urbelim LTDA, Vinícius Corvelim",
            "linha": 1244
          },
          {
            "rotulo": "Data e Hora *",
            "tipo": "datetime-local",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1245
          },
          {
            "rotulo": "Endereço do atendimento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1246
          },
          {
            "rotulo": "Status",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Agendada, Em execução, Concluída, Cancelada",
            "linha": 1247
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1248
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1249
          }
        ],
        "acoes": [
          "📷",
          "OS",
          "✉ Enviar",
          "📲 Zap",
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "TÍTULO / SERVIÇO",
          "CLIENTE",
          "DATA E HORA",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Agenda e OS",
          "Editar — Agenda e OS"
        ],
        "capturas": [
          "capturas/S-51.png"
        ],
        "secoesLinha": 1234,
        "acoesLinha": 1236,
        "colunasLinha": 1238
      },
      {
        "id": "S-52",
        "titulo": "Clientes · Editar",
        "linha": 1255,
        "ancora": "s-52-clientes-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1267
          },
          {
            "rotulo": "Nome / Razão Social *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1268
          },
          {
            "rotulo": "CPF/CNPJ",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1269
          },
          {
            "rotulo": "RG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1270
          },
          {
            "rotulo": "Inscrição Estadual",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1271
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1272
          },
          {
            "rotulo": "Celular / Telefone",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1273
          },
          {
            "rotulo": "E-mail",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1274
          },
          {
            "rotulo": "CEP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1275
          },
          {
            "rotulo": "Logradouro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1276
          },
          {
            "rotulo": "Número",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1277
          },
          {
            "rotulo": "Bairro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1278
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1279
          },
          {
            "rotulo": "UF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1280
          },
          {
            "rotulo": "Ativo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 1, 0",
            "linha": 1281
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CPF/CNPJ",
          "WHATSAPP",
          "CIDADE",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Clientes",
          "Editar — Clientes"
        ],
        "capturas": [
          "capturas/S-52.png"
        ],
        "secoesLinha": 1259,
        "acoesLinha": 1261,
        "colunasLinha": 1263
      },
      {
        "id": "S-53",
        "titulo": "Fornecedores · Editar",
        "linha": 1287,
        "ancora": "s-53-fornecedores-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1299
          },
          {
            "rotulo": "Nome / Razão Social *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1300
          },
          {
            "rotulo": "CNPJ/CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1301
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1302
          },
          {
            "rotulo": "Segmento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1303
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1304
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME / RAZÃO SOCIAL",
          "CNPJ/CPF",
          "WHATSAPP",
          "SEGMENTO",
          "AÇÕES"
        ],
        "secoes": [
          "Fornecedores",
          "Editar — Fornecedores"
        ],
        "capturas": [
          "capturas/S-53.png"
        ],
        "secoesLinha": 1291,
        "acoesLinha": 1293,
        "colunasLinha": 1295
      },
      {
        "id": "S-54",
        "titulo": "Funcionários · Editar",
        "linha": 1310,
        "ancora": "s-54-funcionarios-editar",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1322
          },
          {
            "rotulo": "Nome *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Incremento any",
            "linha": 1323
          },
          {
            "rotulo": "Função (escolha na lista ou digite a sua)",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · advogado(a) sócio(a), advogado(a) associado(a), estagiário(a) de Direito, assistente jurídico, secretária, advogado(a) correspondente, atendente, recepção, vendedor, motorista, auxiliar, gerente, financeiro, limpeza, outro, ✎ outra (digitar)",
            "linha": 1324
          },
          {
            "rotulo": "CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1325
          },
          {
            "rotulo": "RG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1326
          },
          {
            "rotulo": "Telefone",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1327
          },
          {
            "rotulo": "E-mail",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1328
          },
          {
            "rotulo": "CEP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1329
          },
          {
            "rotulo": "Endereço",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1330
          },
          {
            "rotulo": "Bairro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1331
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1332
          },
          {
            "rotulo": "UF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1333
          },
          {
            "rotulo": "Comissão (%)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento any",
            "linha": 1334
          },
          {
            "rotulo": "Ativo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 1, 0",
            "linha": 1335
          }
        ],
        "acoes": [
          "Editar",
          "🗑️",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "NOME",
          "FUNÇÃO",
          "CPF",
          "TELEFONE",
          "COMISSÃO (%)",
          "ATIVO",
          "AÇÕES"
        ],
        "secoes": [
          "Funcionários",
          "Editar — Funcionários"
        ],
        "capturas": [
          "capturas/S-54.png"
        ],
        "secoesLinha": 1314,
        "acoesLinha": 1316,
        "colunasLinha": 1318
      },
      {
        "id": "S-55",
        "titulo": "Fechamento Mensal · Documentos",
        "linha": 1341,
        "ancora": "s-55-fechamento-mensal-documentos",
        "campos": [],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "+ Arquivo",
          "Importar pasta",
          "Excluir tudo do mês"
        ],
        "colunas": [
          "ARQUIVO",
          "STATUS",
          "FORNECEDOR",
          "CLASSE",
          "DATA",
          "VALOR",
          "OK",
          "AÇÕES"
        ],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-55.png"
        ],
        "secoesLinha": 1345,
        "acoesLinha": 1347,
        "colunasLinha": 1349
      },
      {
        "id": "S-56",
        "titulo": "Fechamento Mensal · Lançamentos",
        "linha": 1357,
        "ancora": "s-56-fechamento-mensal-lancamentos",
        "campos": [],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "+ Novo lançamento"
        ],
        "colunas": [],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-56.png"
        ],
        "secoesLinha": 1361,
        "acoesLinha": 1363
      },
      {
        "id": "S-57",
        "titulo": "Fechamento Mensal · Contas",
        "linha": 1371,
        "ancora": "s-57-fechamento-mensal-contas",
        "campos": [],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "+ Nova conta"
        ],
        "colunas": [
          "CONTA",
          "TIPO",
          "BANCO",
          "AGÊNCIA/NÚMERO",
          "SALDO INICIAL",
          "SALDO ATUAL",
          "AÇÕES"
        ],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-57.png"
        ],
        "secoesLinha": 1375,
        "acoesLinha": 1377,
        "colunasLinha": 1379
      },
      {
        "id": "S-58",
        "titulo": "Fechamento Mensal · Planilhas",
        "linha": 1387,
        "ancora": "s-58-fechamento-mensal-planilhas",
        "campos": [],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "Gerar planilha (Nov/2026)"
        ],
        "colunas": [
          "MÊS",
          "STATUS",
          "E-MAIL DO CONTADOR",
          "AÇÕES"
        ],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-58.png"
        ],
        "secoesLinha": 1391,
        "acoesLinha": 1393,
        "colunasLinha": 1395
      },
      {
        "id": "S-59",
        "titulo": "Fechamento Mensal · Config",
        "linha": 1403,
        "ancora": "s-59-fechamento-mensal-config",
        "campos": [
          {
            "rotulo": "ID/Sigla da empresa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1413
          },
          {
            "rotulo": "Empresa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1414
          },
          {
            "rotulo": "CNPJ",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1415
          },
          {
            "rotulo": "Nome do contador",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1416
          },
          {
            "rotulo": "E-mail do contador",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1417
          }
        ],
        "acoes": [
          "‹",
          "›",
          "Painel",
          "Documentos",
          "Lançamentos",
          "Contas",
          "Planilhas",
          "Config",
          "+ regra",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [
          "Fechamento Mensal"
        ],
        "capturas": [
          "capturas/S-59.png"
        ],
        "secoesLinha": 1407,
        "acoesLinha": 1409
      },
      {
        "id": "S-60",
        "titulo": "Notas Fiscais · Config. Fiscal",
        "linha": 1423,
        "ancora": "s-60-notas-fiscais-config-fiscal",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1435
          },
          {
            "rotulo": "Modo de emissão",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Homologação (teste), MEI — emissor público, Gateway, Direto (certificado A1)",
            "linha": 1436
          },
          {
            "rotulo": "Ambiente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Homologação (teste), Produção",
            "linha": 1437
          },
          {
            "rotulo": "Regime",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · MEI, Simples Nacional, Regime normal",
            "linha": 1438
          },
          {
            "rotulo": "CNPJ do emitente",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1439
          },
          {
            "rotulo": "Razão social",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1440
          },
          {
            "rotulo": "Inscrição Municipal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1441
          },
          {
            "rotulo": "Município (código IBGE)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1442
          },
          {
            "rotulo": "Item da lista (LC 116)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1443
          },
          {
            "rotulo": "Código nacional do serviço (6 dígitos)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · automático pelo item · Máx. de caracteres 8",
            "linha": 1444
          },
          {
            "rotulo": "Alíquota ISS (%)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Incremento 0.01",
            "linha": 1445
          },
          {
            "rotulo": "Gateway — URL base",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1446
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "password",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1447
          },
          {
            "rotulo": "E-mail do contador",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1448
          },
          {
            "rotulo": "E-mail remetente (respostas)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1449
          },
          {
            "rotulo": "Enviar NFS-e ao cliente por e-mail",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Sim, Não",
            "linha": 1450
          },
          {
            "rotulo": "Enviar ao contador todo mês",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Sim, Não",
            "linha": 1451
          },
          {
            "rotulo": "fiscalPfx",
            "tipo": "file",
            "obrigatorio": "A confirmar",
            "formato": "Aceita .pfx,.p12",
            "linha": 1452
          },
          {
            "rotulo": "Senha do certificado",
            "tipo": "password",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1453
          }
        ],
        "acoes": [
          "Enviar ao contador",
          "Config. Fiscal",
          "Emissor Nacional",
          "Portal NFS-e da Prefeitura",
          "Mostrar senha",
          "Enviar certificado",
          "MEI: abra o Emissor Público (gov.br) para emitir sem certificado.",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [
          "#",
          "CLIENTE",
          "TIPO",
          "NÚMERO",
          "VALOR (R$)",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Notas Fiscais",
          "Configuração Fiscal — NFS-e Nacional"
        ],
        "capturas": [
          "capturas/S-60.png"
        ],
        "secoesLinha": 1427,
        "acoesLinha": 1429,
        "colunasLinha": 1431
      },
      {
        "id": "S-61",
        "titulo": "Suporte · + Novo chamado",
        "linha": 1459,
        "ancora": "s-61-suporte-novo-chamado",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1469
          },
          {
            "rotulo": "Assunto *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1470
          },
          {
            "rotulo": "Descreva o que está acontecendo (quanto mais detalhes, melhor a resposta) *",
            "tipo": "textarea",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1471
          }
        ],
        "acoes": [
          "📕 Tutorial (PDF)",
          "+ Novo chamado",
          "✕",
          "Enviar e receber a resposta"
        ],
        "colunas": [],
        "secoes": [
          "Suporte",
          "🆘 Novo chamado"
        ],
        "capturas": [
          "capturas/S-61.png"
        ],
        "secoesLinha": 1463,
        "acoesLinha": 1465
      },
      {
        "id": "S-62",
        "titulo": "Configurações · 🧩 Menu",
        "linha": 1477,
        "ancora": "s-62-configuracoes-menu",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1489
          },
          {
            "rotulo": "Chave Pix (recebimentos)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · CPF, CNPJ, e-mail ou celular",
            "linha": 1490
          },
          {
            "rotulo": "Dados bancários (depósito)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · banco · agência · conta",
            "linha": 1491
          },
          {
            "rotulo": "Validade do orçamento (dias)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 7",
            "linha": 1492
          },
          {
            "rotulo": "🤖 Régua de cobrança automática",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1493
          },
          {
            "rotulo": "WhatsApp de avisos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · (62) 99999-0000",
            "linha": 1494
          },
          {
            "rotulo": "E-mail p/ orçamentos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · contato@suaempresa.com.br",
            "linha": 1495
          },
          {
            "rotulo": "menuCfgOp",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 🌐 Geral (todos), 👤 Operador Demonstração (operador), 👤 Dono Demonstração (dono)",
            "linha": 1496
          },
          {
            "rotulo": "Painel de Prazos e Audiências",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1497
          },
          {
            "rotulo": "Custo da Hora do Escritório",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1498
          },
          {
            "rotulo": "Processos e Casos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1499
          },
          {
            "rotulo": "Prazos e Audiências",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1500
          },
          {
            "rotulo": "Atendimentos e Consultas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1501
          },
          {
            "rotulo": "Honorários e Parcelas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1502
          },
          {
            "rotulo": "Andamento em Link para o Cliente",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1503
          },
          {
            "rotulo": "Agenda e OS",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1504
          },
          {
            "rotulo": "Clientes",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1505
          },
          {
            "rotulo": "Fornecedores",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1506
          },
          {
            "rotulo": "Funcionários",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1507
          },
          {
            "rotulo": "Anexos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1508
          },
          {
            "rotulo": "Mapas e Rotas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1509
          },
          {
            "rotulo": "Otimização de Rotas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1510
          },
          {
            "rotulo": "Fechamento Mensal",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1511
          },
          {
            "rotulo": "Cobrança",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1512
          },
          {
            "rotulo": "Contas a Receber",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1513
          },
          {
            "rotulo": "Contas a Pagar",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1514
          },
          {
            "rotulo": "Controle de Caixa",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1515
          },
          {
            "rotulo": "Notas Fiscais",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1516
          },
          {
            "rotulo": "Relatórios",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1517
          },
          {
            "rotulo": "Usuários",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1518
          },
          {
            "rotulo": "Dados sensíveis",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1519
          },
          {
            "rotulo": "Suporte",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1520
          },
          {
            "rotulo": "Meus Dados",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 1521
          }
        ],
        "acoes": [
          "Criar variáveis padrão",
          "✉️ E-mail próprio",
          "🧩 Menu",
          "Editar",
          "🗑️",
          "✕",
          "Salvar"
        ],
        "colunas": [
          "#",
          "VARIÁVEL",
          "VALOR",
          "DESCRIÇÃO",
          "AÇÕES"
        ],
        "secoes": [
          "Configurações",
          "🧩 Módulos do menu"
        ],
        "capturas": [
          "capturas/S-62.png"
        ],
        "secoesLinha": 1481,
        "acoesLinha": 1483,
        "colunasLinha": 1485
      },
      {
        "id": "S-63",
        "titulo": "Configurações · ✉️ E-mail próprio",
        "linha": 1527,
        "ancora": "s-63-configuracoes-e-mail-proprio",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1539
          },
          {
            "rotulo": "Chave Pix (recebimentos)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · CPF, CNPJ, e-mail ou celular",
            "linha": 1540
          },
          {
            "rotulo": "Dados bancários (depósito)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · banco · agência · conta",
            "linha": 1541
          },
          {
            "rotulo": "Validade do orçamento (dias)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 7",
            "linha": 1542
          },
          {
            "rotulo": "🤖 Régua de cobrança automática",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1543
          },
          {
            "rotulo": "WhatsApp de avisos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · (62) 99999-0000",
            "linha": 1544
          },
          {
            "rotulo": "E-mail p/ orçamentos",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · contato@suaempresa.com.br",
            "linha": 1545
          }
        ],
        "acoes": [
          "Criar variáveis padrão",
          "✉️ E-mail próprio",
          "🧩 Menu",
          "Editar",
          "🗑️",
          "Cancelar"
        ],
        "colunas": [
          "#",
          "VARIÁVEL",
          "VALOR",
          "DESCRIÇÃO",
          "AÇÕES"
        ],
        "secoes": [
          "Configurações",
          "✉️ E-mail próprio (seu domínio)"
        ],
        "capturas": [
          "capturas/S-63.png"
        ],
        "secoesLinha": 1531,
        "acoesLinha": 1533,
        "colunasLinha": 1535
      }
    ],
    "recorrentes": [
      "+ Novo",
      "Agenda e OS",
      "Andamento em Link para o Cliente",
      "Anexos",
      "Atendimentos e Consultas",
      "Clientes",
      "Cobrança",
      "Configurações",
      "Contas a Pagar",
      "Contas a Receber",
      "Controle de Caixa",
      "Custo da Hora do Escritório",
      "D",
      "Dados sensíveis",
      "Fechamento Mensal",
      "Fornecedores",
      "Funcionários",
      "Honorários e Parcelas",
      "Início",
      "Mapas e Rotas",
      "Meus Dados",
      "Minha assinatura",
      "Notas Fiscais",
      "Otimização de Rotas",
      "Ouvir a ajuda desta tela",
      "Painel de Prazos e Audiências",
      "Prazos e Audiências",
      "Processos e Casos",
      "Relatórios",
      "Suporte",
      "Usuários"
    ],
    "lacunas": [
      {
        "texto": "A demonstração foi navegada com os dados predefinidos. Cumprimento de prazo, envio de comunicações, compartilhamento e emissão de NFS-e permanecem como validações de execução.",
        "linha": 1568
      },
      {
        "texto": "As permissões de advogados, assistentes e clientes e a entrega de avisos dependem de validação com perfis próprios.",
        "linha": 1569
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 1570
      }
    ]
  },
  {
    "id": "judite",
    "nome": "Judite",
    "fonte": "Sistemas/Analises/advocacia/judite/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Acesso público à demonstração",
        "linha": 18,
        "ancora": "p-01-acesso-publico-a-demonstracao",
        "campos": [
          {
            "rotulo": "Endereço do servidor MCP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Somente leitura",
            "linha": 28
          }
        ],
        "acoes": [
          "Aparência em modo sistema. Mudar para claro",
          "Fazer login",
          "Ver demonstração",
          "Explorar a demonstração",
          "Processos e publicações",
          "Prazos e agenda",
          "Triagem de processos",
          "Contratos e minutas",
          "Pesquisa com fontes",
          "Clientes e aplicativos",
          "Copiar",
          "Como faço login no meu escritório?",
          "O que posso explorar na demonstração?",
          "Como ativo a Judite e os especialistas?",
          "Posso usar uma assinatura de IA que já tenho?",
          "Quem pode personalizar o escritório?",
          "Como funcionam assinatura e protocolo?",
          "As consultas trazem todas as publicações?",
          "Como o acesso aos dados é controlado?",
          "judite.",
          "Vídeos da plataforma",
          "Ler o guia",
          "Conhecer a equipe",
          "Criar e compartilhar aplicativos",
          "Configurar a conexão MCP",
          "Abrir o guia da Judite",
          "Ver os vídeos"
        ],
        "colunas": [],
        "secoes": [
          "O próximo capítulo do seu escritório.",
          "Do chat ao trabalho do escritório",
          "Processos e publicações",
          "Agentes da Judite",
          "Judite",
          "Ágora",
          "Édito",
          "Escólio",
          "Nómos",
          "Íntegra",
          "Peça à Judite para montar sua visão",
          "Conecte seu assistente à Judite",
          "Servidor MCP da Judite",
          "Acesso e revisão no seu escritório",
          "Acesso individual",
          "Permissões por papel",
          "Revisão por versão",
          "Dúvidas frequentes",
          "Demonstração interativa"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "S-01",
        "titulo": "Chat do escritório demonstrativo",
        "linha": 73,
        "ancora": "s-01-chat-do-escritorio-demonstrativo",
        "campos": [
          {
            "rotulo": "Digite uma mensagem...",
            "tipo": "textbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 83
          }
        ],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Conhecimento",
          "Monitoramento",
          "Conexões",
          "Lembrar em 14 dias",
          "Notificações, 6 não lidas",
          "Personalizar barra lateral",
          "Dispensar",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "J Jardim Azul",
          "acompanhamento",
          "Consulta de uma publicação",
          "exemplo fictício",
          "Ações da conversa",
          "Jardim Azul",
          "publicações e próximos passos",
          "A Ateliê Caminho das Flores",
          "contrato",
          "Ateliê",
          "revisão humana no fluxo",
          "Ateliê",
          "minuta, versões e revisão humana",
          "V Vila Serena",
          "organização de documentos",
          "Vila Serena",
          "inventário de documentos",
          "Não lidas",
          "Resumo semanal",
          "prioridades do escritório",
          "Triagem de um novo atendimento",
          "Favoritos",
          "Comece por aqui",
          "tour da Judite",
          "Copiar para a área de transferência",
          "Executar isto em um agendamento",
          "Criar um agente a partir disto",
          "Responder",
          "Criar uma skill a partir disto",
          "Gerar resposta novamente",
          "Bifurcar em uma nova conversa",
          "Útil",
          "Não foi útil",
          "Adicionar à mensagem",
          "Agente: Judite",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO",
          "Processos e publicações",
          "a conversa sobre a audiência",
          "a triagem de um cliente",
          "o CRM por etapa",
          "minuta do ateliê",
          "o projeto com os documentos",
          "o resumo semanal",
          "carteira por situação",
          "a revisão humana em ação",
          "Caixa de entrada"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 77,
        "acoesLinha": 79
      },
      {
        "id": "S-02",
        "titulo": "Judite",
        "linha": 89,
        "ancora": "s-02-judite",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 93,
        "acoesLinha": 95
      },
      {
        "id": "S-03",
        "titulo": "Nova conversa",
        "linha": 103,
        "ancora": "s-03-nova-conversa",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "Adicionar à mensagem",
          "Carregando…",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 107,
        "acoesLinha": 109
      },
      {
        "id": "S-04",
        "titulo": "Visão geral",
        "linha": 117,
        "ancora": "s-04-visao-geral",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "segunda-feira, 30 de novembro Bom dia, Visitante"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 121,
        "acoesLinha": 123
      },
      {
        "id": "S-05",
        "titulo": "Caixa de entrada 4",
        "linha": 131,
        "ancora": "s-05-caixa-de-entrada-4",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Mais informações",
          "Preferências da caixa de entrada",
          "Todos",
          "Urgentes",
          "Resultados de rotinas",
          "Sugestões",
          "Concluídos",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Caixa de entrada"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 135,
        "acoesLinha": 137
      },
      {
        "id": "S-06",
        "titulo": "J Jardim Azul · acompanhamento",
        "linha": 145,
        "ancora": "s-06-j-jardim-azul-acompanhamento",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Conhecimento",
          "Monitoramento",
          "Conexões",
          "Lembrar em 14 dias",
          "Notificações, 6 não lidas",
          "Personalizar barra lateral",
          "Mais informações",
          "Chats",
          "Recursos",
          "Arquivos",
          "Apps",
          "Instruções",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-06.png"
        ],
        "acoesLinha": 149
      },
      {
        "id": "S-07",
        "titulo": "Novo chat em Jardim Azul · acompanhamento",
        "linha": 157,
        "ancora": "s-07-novo-chat-em-jardim-azul-acompanhamento",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações, 6 não lidas",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "Adicionar à mensagem",
          "Carregando…",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 161,
        "acoesLinha": 163
      },
      {
        "id": "S-08",
        "titulo": "V Vila Serena · organização de documentos",
        "linha": 171,
        "ancora": "s-08-v-vila-serena-organizacao-de-documentos",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "Chats",
          "Recursos",
          "Arquivos",
          "Apps",
          "Instruções",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-08.png"
        ],
        "acoesLinha": 175
      },
      {
        "id": "S-09",
        "titulo": "Novo chat em Vila Serena · organização de documentos",
        "linha": 183,
        "ancora": "s-09-novo-chat-em-vila-serena-organizacao-de-documentos",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 187,
        "acoesLinha": 189
      },
      {
        "id": "S-10",
        "titulo": "A Ateliê Caminho das Flores · contrato",
        "linha": 197,
        "ancora": "s-10-a-atelie-caminho-das-flores-contrato",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações, 6 não lidas",
          "Dispensar",
          "Mais informações",
          "Chats",
          "Recursos",
          "Arquivos",
          "Apps",
          "Instruções",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-10.png"
        ],
        "acoesLinha": 201
      },
      {
        "id": "S-11",
        "titulo": "Novo chat em Ateliê Caminho das Flores · contrato",
        "linha": 209,
        "ancora": "s-11-novo-chat-em-atelie-caminho-das-flores-contrato",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-11.png"
        ],
        "secoesLinha": 213,
        "acoesLinha": 215
      },
      {
        "id": "S-12",
        "titulo": "Todos os projetos",
        "linha": 223,
        "ancora": "s-12-todos-os-projetos",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Projetos"
        ],
        "capturas": [
          "capturas/S-12.png"
        ],
        "secoesLinha": 227,
        "acoesLinha": 229
      },
      {
        "id": "S-13",
        "titulo": "Agentes",
        "linha": 237,
        "ancora": "s-13-agentes",
        "campos": [
          {
            "rotulo": "Pesquisar agentes",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 247
          }
        ],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "Filtrar por status",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Agentes"
        ],
        "capturas": [
          "capturas/S-13.png"
        ],
        "secoesLinha": 241,
        "acoesLinha": 243
      },
      {
        "id": "S-14",
        "titulo": "Workflows",
        "linha": 253,
        "ancora": "s-14-workflows",
        "campos": [
          {
            "rotulo": "Pesquisar workflows",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 263
          }
        ],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "Filtros",
          "PULAR PARA O CONTEÚDO",
          "Execuções"
        ],
        "colunas": [],
        "secoes": [
          "Workflows"
        ],
        "capturas": [
          "capturas/S-14.png"
        ],
        "secoesLinha": 257,
        "acoesLinha": 259
      },
      {
        "id": "S-15",
        "titulo": "Rotinas",
        "linha": 269,
        "ancora": "s-15-rotinas",
        "campos": [
          {
            "rotulo": "Buscar rotinas",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 279
          }
        ],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Rotinas"
        ],
        "capturas": [
          "capturas/S-15.png"
        ],
        "secoesLinha": 273,
        "acoesLinha": 275
      },
      {
        "id": "S-16",
        "titulo": "Datasets",
        "linha": 285,
        "ancora": "s-16-datasets",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Mais informações",
          "Novo dataset",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Datasets"
        ],
        "capturas": [
          "capturas/S-16.png"
        ],
        "secoesLinha": 289,
        "acoesLinha": 291
      },
      {
        "id": "S-17",
        "titulo": "Apps",
        "linha": 299,
        "ancora": "s-17-apps",
        "campos": [
          {
            "rotulo": "Pesquisar aplicativos…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 309
          }
        ],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações, 6 não lidas",
          "Mais informações",
          "Quais apps",
          "Mais ações para Minuta de contrato",
          "Ateliê",
          "Mais ações para Processos",
          "Mais ações para Clientes",
          "Abrir Arquiteto",
          "PULAR PARA O CONTEÚDO",
          "Abrir Minuta de contrato",
          "Ateliê",
          "Abrir Processos",
          "Abrir Clientes"
        ],
        "colunas": [],
        "secoes": [
          "Aplicativos"
        ],
        "capturas": [
          "capturas/S-17.png"
        ],
        "secoesLinha": 303,
        "acoesLinha": 305
      },
      {
        "id": "S-18",
        "titulo": "Bases de conhecimento",
        "linha": 315,
        "ancora": "s-18-bases-de-conhecimento",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Mais informações",
          "Nova base de conhecimento",
          "Bases de conhecimento",
          "Buscar",
          "Integrações",
          "Abrir Arquiteto",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Bases de conhecimento"
        ],
        "capturas": [
          "capturas/S-18.png"
        ],
        "secoesLinha": 319,
        "acoesLinha": 321
      },
      {
        "id": "S-19",
        "titulo": "Tabelas",
        "linha": 329,
        "ancora": "s-19-tabelas",
        "campos": [
          {
            "rotulo": "Pesquisar tabelas…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 339
          }
        ],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "Tabela de tarefas",
          "Nova tabela",
          "Filtros",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Tabelas"
        ],
        "capturas": [
          "capturas/S-19.png"
        ],
        "secoesLinha": 333,
        "acoesLinha": 335
      },
      {
        "id": "S-20",
        "titulo": "Skills",
        "linha": 345,
        "ancora": "s-20-skills",
        "campos": [
          {
            "rotulo": "Pesquisar skills…",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 355
          }
        ],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Conhecimento",
          "Monitoramento",
          "Conexões",
          "Lembrar em 14 dias",
          "Notificações, 6 não lidas",
          "Personalizar barra lateral",
          "Mais informações",
          "Galeria de skills",
          "Nova skill",
          "Filtros",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Skills"
        ],
        "capturas": [
          "capturas/S-20.png"
        ],
        "secoesLinha": 349,
        "acoesLinha": 351
      },
      {
        "id": "S-21",
        "titulo": "Contexto",
        "linha": 361,
        "ancora": "s-21-contexto",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Mais informações",
          "Novo arquivo de contexto",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Contexto"
        ],
        "capturas": [
          "capturas/S-21.png"
        ],
        "secoesLinha": 365,
        "acoesLinha": 367
      },
      {
        "id": "S-22",
        "titulo": "Documentos",
        "linha": 375,
        "ancora": "s-22-documentos",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Mais informações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Documentos"
        ],
        "capturas": [
          "capturas/S-22.png"
        ],
        "secoesLinha": 379,
        "acoesLinha": 381
      },
      {
        "id": "S-23",
        "titulo": "Processos e publicações",
        "linha": 389,
        "ancora": "s-23-processos-e-publicacoes",
        "campos": [],
        "acoes": [
          "Dispensar",
          "Mostrar dicas desta página",
          "Usar tema escuro do app",
          "Atualizar",
          "Atualizar automaticamente",
          "Seguir",
          "Compartilhar",
          "Mais ações",
          "PULAR PARA O CONTEÚDO",
          "Voltar aos aplicativos"
        ],
        "colunas": [],
        "secoes": [
          "Processos"
        ],
        "capturas": [
          "capturas/S-23.png"
        ],
        "secoesLinha": 393,
        "acoesLinha": 395
      },
      {
        "id": "S-24",
        "titulo": "a conversa sobre a audiência",
        "linha": 403,
        "ancora": "s-24-a-conversa-sobre-a-audiencia",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações, 6 não lidas",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "Adicionar à mensagem",
          "Carregando…",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-24.png"
        ],
        "secoesLinha": 407,
        "acoesLinha": 409
      },
      {
        "id": "S-25",
        "titulo": "a triagem de um cliente",
        "linha": 417,
        "ancora": "s-25-a-triagem-de-um-cliente",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-25.png"
        ],
        "secoesLinha": 421,
        "acoesLinha": 423
      },
      {
        "id": "S-26",
        "titulo": "o CRM por etapa",
        "linha": 431,
        "ancora": "s-26-o-crm-por-etapa",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-26.png"
        ],
        "acoesLinha": 435
      },
      {
        "id": "S-27",
        "titulo": "minuta do ateliê",
        "linha": 443,
        "ancora": "s-27-minuta-do-atelie",
        "campos": [],
        "acoes": [
          "Dispensar",
          "Mostrar dicas desta página",
          "Usar tema escuro do app",
          "Seguir",
          "Compartilhar",
          "Mais ações",
          "PULAR PARA O CONTEÚDO",
          "Voltar aos aplicativos"
        ],
        "colunas": [],
        "secoes": [
          "Minuta de contrato",
          "Ateliê"
        ],
        "capturas": [
          "capturas/S-27.png"
        ],
        "secoesLinha": 447,
        "acoesLinha": 449
      },
      {
        "id": "S-28",
        "titulo": "o resumo semanal",
        "linha": 457,
        "ancora": "s-28-o-resumo-semanal",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Conhecimento",
          "Monitoramento",
          "Conexões",
          "Lembrar em 14 dias",
          "Notificações, 6 não lidas",
          "Personalizar barra lateral",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "Adicionar à mensagem",
          "Carregando…",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-28.png"
        ],
        "secoesLinha": 461,
        "acoesLinha": 463
      },
      {
        "id": "S-29",
        "titulo": "carteira por situação",
        "linha": 471,
        "ancora": "s-29-carteira-por-situacao",
        "campos": [],
        "acoes": [
          "Selecionar organização",
          "Notificações",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-29.png"
        ],
        "acoesLinha": 475
      },
      {
        "id": "S-30",
        "titulo": "a revisão humana em ação",
        "linha": 483,
        "ancora": "s-30-a-revisao-humana-em-acao",
        "campos": [],
        "acoes": [
          "Trocar de organização, atual: Escritório de demonstração",
          "Notificações",
          "Buscar conversas",
          "Filtrar e ordenar",
          "Atividade mais recente (lista simples)",
          "Novo chat",
          "Recolher barra lateral de conversas",
          "Adicionar à mensagem",
          "Carregando…",
          "Mostrar os arquivos",
          "Controles do chat",
          "Modo de permissão: Seguir o agente",
          "Uso desta conversa",
          "Modelo",
          "Entrada de voz",
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [
          "Chats"
        ],
        "capturas": [
          "capturas/S-30.png"
        ],
        "secoesLinha": 487,
        "acoesLinha": 489
      },
      {
        "id": "S-31",
        "titulo": "Execuções",
        "linha": 497,
        "ancora": "s-31-execucoes",
        "campos": [],
        "acoes": [
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-31.png"
        ],
        "acoesLinha": 501
      },
      {
        "id": "S-32",
        "titulo": "Abrir Clientes",
        "linha": 509,
        "ancora": "s-32-abrir-clientes",
        "campos": [],
        "acoes": [
          "PULAR PARA O CONTEÚDO"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-32.png"
        ],
        "acoesLinha": 513
      }
    ],
    "recorrentes": [
      "Pesquisar",
      "Recolher a barra lateral",
      "V Visitante visitante@example.com"
    ],
    "lacunas": [
      {
        "texto": "O escritório da demonstração é de leitura e os dados dos projetos são fictícios.",
        "linha": 537
      },
      {
        "texto": "Tratamento de um novo processo, consulta em fonte externa, criação de projeto, compartilhamento e integração de contas dependem de perfil com edição.",
        "linha": 538
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 539
      }
    ]
  },
  {
    "id": "painel-adv",
    "nome": "Painel Adv",
    "fonte": "Sistemas/Analises/advocacia/painel-adv/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Entrada da demonstração",
        "linha": 18,
        "ancora": "p-01-entrada-da-demonstracao",
        "campos": [
          {
            "rotulo": "Nome completo *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · João da Silva",
            "linha": 28
          },
          {
            "rotulo": "E-mail *",
            "tipo": "email",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · joao@escritorio.com.br",
            "linha": 29
          },
          {
            "rotulo": "CPF ou CNPJ *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · 000.000.000-00 · Máx. de caracteres 18",
            "linha": 30
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · (11) 99999-9999 · Máx. de caracteres 15",
            "linha": 31
          },
          {
            "rotulo": "Subdomínio desejado *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · seuescritorio · Mín. de caracteres 3 · Máx. de caracteres 30",
            "linha": 32
          },
          {
            "rotulo": "Mínimo 6 caracteres",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. de caracteres 6",
            "linha": 33
          },
          {
            "rotulo": "Confirme a senha *",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Repita a senha · Mín. de caracteres 6",
            "linha": 34
          },
          {
            "rotulo": "Insira seu cupom",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 35
          }
        ],
        "acoes": [
          "O sistema é gratuito? +",
          "Quantos processos e advogados posso cadastrar? +",
          "Como funciona a IA Jurídica? +",
          "Onde ficam guardados meus documentos, provas e autos? +",
          "Funciona com todos os tribunais? +",
          "Como é feita a configuração inicial? +",
          "👁️",
          "Aplicar",
          "COMEÇAR 66 DIAS GRÁTIS",
          "Falar com o suporte",
          "PREÇOS",
          "FAQ",
          "VER DEMO",
          "MINHA CONTA",
          "CRIAR CONTA GRÁTIS",
          "COMEÇAR 66 DIAS GRÁTIS →",
          "CRIAR MEU SITE AGORA →",
          "VER SITE DE EXEMPLO →",
          "Preços",
          "Perguntas frequentes",
          "Ver demonstração",
          "Política de Privacidade",
          "Termos de Uso",
          "PRIVACIDADE",
          "TERMOS",
          "CONTATO"
        ],
        "colunas": [],
        "secoes": [
          "Site, Sistema e Serviços 66 dias grátis",
          "Tudo que seu escritório precisa em um só lugar",
          "Seu escritório ganha um site completo — incluso no plano",
          "Dr. Seu Nome",
          "Advocacia",
          "O que dizem nossos clientes",
          "Transparência total na precificação",
          "66 dias grátis. Depois, PRO.",
          "Perguntas frequentes",
          "Transforme seu escritório hoje mesmo",
          "🚀 Crie sua conta",
          "Navegação",
          "Legal",
          "Suporte"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "S-01",
        "titulo": "Dashboard do Escritório",
        "linha": 73,
        "ancora": "s-01-dashboard-do-escritorio",
        "campos": [],
        "acoes": [
          "Contratar Plano Real →"
        ],
        "colunas": [
          "ADVOGADO",
          "PROCESSOS",
          "CLIENTES",
          "URGENTES",
          "ARQUIVADOS",
          "E-MAIL"
        ],
        "secoes": [
          "Dashboard do Escritório",
          "Processos por Status",
          "Processos por Área",
          "Prazos Próximos (até 14 dias)",
          "Desempenho por Advogado",
          "Processos por Advogado",
          "Clientes por Advogado",
          "Resumo Rápido",
          "Últimos Processos Modificados"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 77,
        "acoesLinha": 79,
        "colunasLinha": 81
      },
      {
        "id": "S-02",
        "titulo": "Processos",
        "linha": 89,
        "ancora": "s-02-processos",
        "campos": [],
        "acoes": [
          "Novo Processo",
          "Processar",
          "Pesquisar",
          "Eliminar Processo",
          "Importar Processos",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "PROCESSO (CNJ)",
          "CLIENTE",
          "ÁREA",
          "PRAZO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Gestão de Processos"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 93,
        "acoesLinha": 95,
        "colunasLinha": 97
      },
      {
        "id": "S-03",
        "titulo": "Clientes",
        "linha": 105,
        "ancora": "s-03-clientes",
        "campos": [
          {
            "rotulo": "Buscar por nome, email ou CPF",
            "tipo": "search",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 117
          }
        ],
        "acoes": [
          "Novo Cliente",
          "Abrir",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "CLIENTE",
          "E-MAIL / CPF",
          "CONTATO",
          "PROCESSOS",
          "STATUS",
          "AÇÃO"
        ],
        "secoes": [
          "Carteira de Clientes"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 109,
        "acoesLinha": 111,
        "colunasLinha": 113
      },
      {
        "id": "S-04",
        "titulo": "Acompanhamento",
        "linha": 123,
        "ancora": "s-04-acompanhamento",
        "campos": [],
        "acoes": [
          "Novo Monitoramento",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Acompanhamento de Processos",
          "Monitoramentos Ativos"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 127,
        "acoesLinha": 129
      },
      {
        "id": "S-05",
        "titulo": "Publicação",
        "linha": 137,
        "ancora": "s-05-publicacao",
        "campos": [
          {
            "rotulo": "Data Início",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 147
          },
          {
            "rotulo": "Data Fim",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 148
          },
          {
            "rotulo": "Filtrar Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os tipos, 📩 Intimações, 📋 Citações, ⚖️ Sentenças, 🏛️ Acórdãos, 📝 Despachos, 📰 Editais, 📅 Pautas, 🗓️ Audiências",
            "linha": 149
          },
          {
            "rotulo": "Filtrar",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todas, Não lidas, Vinculadas a processo",
            "linha": 150
          }
        ],
        "acoes": [
          "Buscar Publicações",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Publicações - Diário Oficial",
          "Publicações Encontradas 0"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 141,
        "acoesLinha": 143
      },
      {
        "id": "S-06",
        "titulo": "Financeiro",
        "linha": 156,
        "ancora": "s-06-financeiro",
        "campos": [],
        "acoes": [
          "Contratar Plano Real →"
        ],
        "colunas": [
          "ADVOGADO",
          "GANHOS (MÊS)",
          "REPASSES (MÊS)"
        ],
        "secoes": [
          "Financeiro",
          "Histórico Mensal (Pago)",
          "Visão Master — Ganhos por Advogado (mês)",
          "Cobranças Pendentes por Cliente"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 160,
        "acoesLinha": 162,
        "colunasLinha": 164
      },
      {
        "id": "S-07",
        "titulo": "Avisos",
        "linha": 172,
        "ancora": "s-07-avisos",
        "campos": [
          {
            "rotulo": "Digite sua mensagem oficial aqui...",
            "tipo": "textarea",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 182
          },
          {
            "rotulo": "MARCAR URGENTE (ENVIA E-MAIL)",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 183
          }
        ],
        "acoes": [
          "Publicar",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Quadro de Avisos Oficial",
          "Novo Comunicado"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 176,
        "acoesLinha": 178
      },
      {
        "id": "S-08",
        "titulo": "Assistentes",
        "linha": 189,
        "ancora": "s-08-assistentes",
        "campos": [],
        "acoes": [
          "Adicionar Assistente",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Meus Assistentes",
          "Nenhum assistente cadastrado",
          "Permissões do Assistente"
        ],
        "capturas": [
          "capturas/S-08.png"
        ],
        "secoesLinha": 193,
        "acoesLinha": 195
      },
      {
        "id": "S-09",
        "titulo": "Aprovações",
        "linha": 203,
        "ancora": "s-09-aprovacoes",
        "campos": [],
        "acoes": [
          "Atualizar",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Aprovações Pendentes",
          "Nenhuma aprovação pendente"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 207,
        "acoesLinha": 209
      },
      {
        "id": "S-10",
        "titulo": "Advogados",
        "linha": 217,
        "ancora": "s-10-advogados",
        "campos": [
          {
            "rotulo": "Buscar por nome, email ou OAB",
            "tipo": "search",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 227
          }
        ],
        "acoes": [
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Advogados Associados"
        ],
        "capturas": [
          "capturas/S-10.png"
        ],
        "secoesLinha": 221,
        "acoesLinha": 223
      },
      {
        "id": "S-11",
        "titulo": "Solicitações 1",
        "linha": 233,
        "ancora": "s-11-solicitacoes-1",
        "campos": [],
        "acoes": [
          "Pedidos de Serviços 0",
          "Associados 1",
          "Todos (0)",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Solicitações de Serviços"
        ],
        "capturas": [
          "capturas/S-11.png"
        ],
        "secoesLinha": 237,
        "acoesLinha": 239
      },
      {
        "id": "S-12",
        "titulo": "Pesquisar Terceiros",
        "linha": 247,
        "ancora": "s-12-pesquisar-terceiros",
        "campos": [
          {
            "rotulo": "Termo de busca",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Escolha o tipo de busca ao lado →",
            "linha": 257
          },
          {
            "rotulo": "Tipo",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · — Escolha o tipo —, Por nome, Por CPF/CNPJ, Por OAB",
            "linha": 258
          }
        ],
        "acoes": [
          "Diário Oficial",
          "Veículos",
          "Pesquisar",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Pesquisar Terceiros",
          "Busca de Processos",
          "Pesquise advogados e partes interessadas"
        ],
        "capturas": [
          "capturas/S-12.png"
        ],
        "secoesLinha": 251,
        "acoesLinha": 253
      },
      {
        "id": "S-13",
        "titulo": "Dúvidas",
        "linha": 264,
        "ancora": "s-13-duvidas",
        "campos": [
          {
            "rotulo": "� Cliente (opcional)",
            "tipo": "select-one",
            "obrigatorio": "Indicado como opcional",
            "formato": "Opções · -- Nenhum cliente selecionado --, Ana Beatriz Ferreira - 456.789.123-00, Bruno Bernardes, Carla Mendes Oliveira - 654.321.789-00, Cliente Demo, João Carlos Almeida - 987.654.321-00, Maria da Silva Santos - 123.456.789-00, Pedro Henrique Costa - 321.654.987-00",
            "linha": 274
          },
          {
            "rotulo": "Processo (opcional)",
            "tipo": "select-one",
            "obrigatorio": "Indicado como opcional",
            "formato": "Opções · -- Selecione um cliente primeiro -- · Desabilitado",
            "linha": 275
          },
          {
            "rotulo": "duvidas-arquivo",
            "tipo": "file",
            "obrigatorio": "A confirmar",
            "formato": "Aceita .pdf,.txt,.doc,.docx,.jpg,.jpeg,.png,.webp,.gif,.mp3,.m4a,.wav,.ogg,.aac,.flac,.webm,.mpeg",
            "linha": 276
          },
          {
            "rotulo": "Digite sua dúvida jurídica aqui... (Pressione Enter para enviar, Shift+Enter para nova linha)",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 277
          }
        ],
        "acoes": [
          "Anexar documento (PDF, TXT, DOCX)",
          "Enviar áudio para transcrição (MP3, M4A, WAV)",
          "Enviar imagem para análise (JPG, PNG, WEBP)",
          "Enviar",
          "Próximos passos do processo",
          "Prazo para recurso",
          "Resumir movimentações",
          "Documentos necessários",
          "Explicar artigo de lei",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Assistente Jurídico IA"
        ],
        "capturas": [
          "capturas/S-13.png"
        ],
        "secoesLinha": 268,
        "acoesLinha": 270
      },
      {
        "id": "S-14",
        "titulo": "Processos · Novo Processo",
        "linha": 283,
        "ancora": "s-14-processos-novo-processo",
        "campos": [],
        "acoes": [
          "Abrir Novo Processo Ainda será peticionado. Não possui número CNJ.",
          "Adicionar Processo Existente Já possui número CNJ. Busca automática via Escavador.",
          "Novo Processo",
          "Processar",
          "Pesquisar",
          "Eliminar Processo",
          "Importar Processos",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "PROCESSO (CNJ)",
          "CLIENTE",
          "ÁREA",
          "PRAZO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "O que deseja fazer?",
          "Gestão de Processos"
        ],
        "capturas": [
          "capturas/S-14.png"
        ],
        "secoesLinha": 287,
        "acoesLinha": 289,
        "colunasLinha": 291
      },
      {
        "id": "S-15",
        "titulo": "Processos · Pesquisar",
        "linha": 299,
        "ancora": "s-15-processos-pesquisar",
        "campos": [
          {
            "rotulo": "Digite o número do processo (CNJ)...",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 311
          }
        ],
        "acoes": [
          "Novo Processo",
          "Processar",
          "Pesquisar",
          "Consultar",
          "Histórico de consultas",
          "Eliminar Processo",
          "Importar Processos",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "PROCESSO (CNJ)",
          "CLIENTE",
          "ÁREA",
          "PRAZO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Gestão de Processos",
          "Pesquisar Processos"
        ],
        "capturas": [
          "capturas/S-15.png"
        ],
        "secoesLinha": 303,
        "acoesLinha": 305,
        "colunasLinha": 307
      },
      {
        "id": "S-16",
        "titulo": "Processos · Importar Processos",
        "linha": 317,
        "ancora": "s-16-processos-importar-processos",
        "campos": [],
        "acoes": [
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-16.png"
        ],
        "acoesLinha": 321
      },
      {
        "id": "S-17",
        "titulo": "Clientes · Novo Cliente",
        "linha": 329,
        "ancora": "s-17-clientes-novo-cliente",
        "campos": [
          {
            "rotulo": "Buscar por nome, email ou CPF",
            "tipo": "search",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 341
          },
          {
            "rotulo": "NOME COMPLETO *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 342
          },
          {
            "rotulo": "E-MAIL DE ACESSO *",
            "tipo": "email",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · cliente@email.com",
            "linha": 343
          },
          {
            "rotulo": "SENHA PROVISÓRIA *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 344
          }
        ],
        "acoes": [
          "Novo Cliente",
          "Abrir",
          "Salvar Cadastro",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "CLIENTE",
          "E-MAIL / CPF",
          "CONTATO",
          "PROCESSOS",
          "STATUS",
          "AÇÃO"
        ],
        "secoes": [
          "Carteira de Clientes",
          "Novo Cadastro de Cliente"
        ],
        "capturas": [
          "capturas/S-17.png"
        ],
        "secoesLinha": 333,
        "acoesLinha": 335,
        "colunasLinha": 337
      },
      {
        "id": "S-18",
        "titulo": "Clientes · Abrir",
        "linha": 350,
        "ancora": "s-18-clientes-abrir",
        "campos": [
          {
            "rotulo": "Buscar por nome, email ou CPF",
            "tipo": "search",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 362
          }
        ],
        "acoes": [
          "Novo Cliente",
          "Abrir",
          "Dados",
          "Documentos",
          "Configurações",
          "Copiar CPF",
          "Copiar telefone",
          "Editar Perfil",
          "Adicionar Processo",
          "Cobrar Honorários",
          "Desativar",
          "Excluir",
          "Fechar",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "CLIENTE",
          "E-MAIL / CPF",
          "CONTATO",
          "PROCESSOS",
          "STATUS",
          "AÇÃO"
        ],
        "secoes": [
          "Carteira de Clientes",
          "Bruno Bernardes",
          "Processos Vinculados",
          "Consultas de veículos"
        ],
        "capturas": [
          "capturas/S-18.png"
        ],
        "secoesLinha": 354,
        "acoesLinha": 356,
        "colunasLinha": 358
      },
      {
        "id": "S-19",
        "titulo": "Acompanhamento · Novo Monitoramento",
        "linha": 368,
        "ancora": "s-19-acompanhamento-novo-monitoramento",
        "campos": [
          {
            "rotulo": "CLIENTE/EMPRESA *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Selecione o cliente/empresa..., Bruno Bernardes (brunno.henrique.7@gmail.com), João Carlos Almeida (joao@demo.painel.adv.br), Ana Beatriz Ferreira (ana@demo.painel.adv.br), Pedro Henrique Costa (pedro@demo.painel.adv.br), Carla Mendes Oliveira (carla@demo.painel.adv.br), Maria da Silva Santos (maria@demo.painel.adv.br), Cliente Demo (cliente@demo.painel.adv.br)",
            "linha": 378
          }
        ],
        "acoes": [
          "Novo Monitoramento",
          "Cancelar",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Acompanhamento de Processos",
          "Adicionar Monitoramento",
          "Monitoramentos Ativos"
        ],
        "capturas": [
          "capturas/S-19.png"
        ],
        "secoesLinha": 372,
        "acoesLinha": 374
      },
      {
        "id": "S-20",
        "titulo": "Assistentes · Adicionar Assistente",
        "linha": 384,
        "ancora": "s-20-assistentes-adicionar-assistente",
        "campos": [
          {
            "rotulo": "Nome Completo *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Nome do assistente",
            "linha": 394
          },
          {
            "rotulo": "E-mail *",
            "tipo": "email",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · email@exemplo.com",
            "linha": 395
          },
          {
            "rotulo": "Senha *",
            "tipo": "password",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Mínimo 6 caracteres",
            "linha": 396
          }
        ],
        "acoes": [
          "Adicionar Assistente",
          "✕",
          "Cancelar",
          "Criar Assistente",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Meus Assistentes",
          "Nenhum assistente cadastrado",
          "Permissões do Assistente",
          "Novo Assistente"
        ],
        "capturas": [
          "capturas/S-20.png"
        ],
        "secoesLinha": 388,
        "acoesLinha": 390
      },
      {
        "id": "S-21",
        "titulo": "Solicitações 1 · Associados 1",
        "linha": 402,
        "ancora": "s-21-solicitacoes-1-associados-1",
        "campos": [
          {
            "rotulo": "assocFilterStatus",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos, Pendentes, Aprovados, Recusados",
            "linha": 412
          }
        ],
        "acoes": [
          "Pedidos de Serviços 0",
          "Associados 1",
          "Aprovar",
          "Recusar",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Solicitações de Serviços"
        ],
        "capturas": [
          "capturas/S-21.png"
        ],
        "secoesLinha": 406,
        "acoesLinha": 408
      },
      {
        "id": "S-22",
        "titulo": "Pesquisar Terceiros · Diário Oficial",
        "linha": 418,
        "ancora": "s-22-pesquisar-terceiros-diario-oficial",
        "campos": [
          {
            "rotulo": "Nome / Sobrenome *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Placeholder · Ex: João da Silva",
            "linha": 428
          },
          {
            "rotulo": "OAB (opcional)",
            "tipo": "text",
            "obrigatorio": "Indicado como opcional",
            "formato": "Placeholder · Ex: 123456/SP",
            "linha": 429
          },
          {
            "rotulo": "Data Início",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 430
          },
          {
            "rotulo": "Data Fim",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 431
          }
        ],
        "acoes": [
          "Diário Oficial",
          "Veículos",
          "Buscar Publicações",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Pesquisar Terceiros",
          "Diário Oficial",
          "Pesquise publicações de terceiros"
        ],
        "capturas": [
          "capturas/S-22.png"
        ],
        "secoesLinha": 422,
        "acoesLinha": 424
      },
      {
        "id": "S-23",
        "titulo": "Pesquisar Terceiros · Veículos",
        "linha": 437,
        "ancora": "s-23-pesquisar-terceiros-veiculos",
        "campos": [
          {
            "rotulo": "Processo / cliente *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · — Selecione o processo a que a consulta se refere —, Ana Beatriz Ferreira · 0009876-54.2025.5.02.0001, Carla Mendes Oliveira · 0007777-22.2026.8.26.0100, João Carlos Almeida · 0005678-90.2023.8.26.0001, Maria da Silva Santos · 0001234-56.2024.8.26.0100, Maria da Silva Santos · 0002222-33.2025.8.26.0002, Pedro Henrique Costa · 0003210-11.2025.8.26.0050",
            "linha": 447
          },
          {
            "rotulo": "CPF ou CNPJ",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite o CPF (000.000.000-00) ou CNPJ...",
            "linha": 448
          },
          {
            "rotulo": "veic-hist-cliente",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Todos os clientes, Ana Beatriz Ferreira, Carla Mendes Oliveira, João Carlos Almeida, Maria da Silva Santos, Pedro Henrique Costa",
            "linha": 449
          }
        ],
        "acoes": [
          "Diário Oficial",
          "Veículos",
          "Consultar",
          "Configurações",
          "Contratar Plano Real →"
        ],
        "colunas": [],
        "secoes": [
          "Pesquisar Terceiros",
          "Veículos por CPF/CNPJ",
          "Consulta de veículos",
          "Histórico de consultas"
        ],
        "capturas": [
          "capturas/S-23.png"
        ],
        "secoesLinha": 441,
        "acoesLinha": 443
      },
      {
        "id": "S-24",
        "titulo": "Processos · Abrir Novo Processo",
        "linha": 455,
        "ancora": "s-24-processos-abrir-novo-processo",
        "campos": [
          {
            "rotulo": "CLIENTE *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Selecione o cliente..., Bruno Bernardes (brunno.henrique.7@gmail.com), João Carlos Almeida (joao@demo.painel.adv.br), Ana Beatriz Ferreira (ana@demo.painel.adv.br), Pedro Henrique Costa (pedro@demo.painel.adv.br), Carla Mendes Oliveira (carla@demo.painel.adv.br), Maria da Silva Santos (maria@demo.painel.adv.br), Cliente Demo (cliente@demo.painel.adv.br)",
            "linha": 467
          },
          {
            "rotulo": "ADVOGADO RESPONSÁVEL *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Selecione o advogado..., Advogado Demo (advogado@demo.painel.adv.br)",
            "linha": 468
          },
          {
            "rotulo": "ORIGEM DO CLIENTE",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Advogado trouxe, Advocacia trouxe",
            "linha": 469
          },
          {
            "rotulo": "DATA LIMITE",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 470
          },
          {
            "rotulo": "DESCRIÇÃO DO PRAZO (OPCIONAL)",
            "tipo": "text",
            "obrigatorio": "Indicado como opcional",
            "formato": "Placeholder · Ex: Contestação, Réplica, Recurso...",
            "linha": 471
          },
          {
            "rotulo": "TIPO DE HONORÁRIO *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Contratual (Valor fixo), Êxito (% sobre causa)",
            "linha": 472
          },
          {
            "rotulo": "VALOR TOTAL (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 0,00 · Mín. 0 · Incremento 0.01",
            "linha": 473
          },
          {
            "rotulo": "PARCELAS",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Incremento 1",
            "linha": 474
          },
          {
            "rotulo": "SIM",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 475
          },
          {
            "rotulo": "NÃO",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 476
          },
          {
            "rotulo": "ESTRATÉGIA DO PROCESSO ● IMPORTANTE PARA IA",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Descreva a estratégia: alegar nulidade, buscar acordo, contestar perícia...",
            "linha": 477
          },
          {
            "rotulo": "TIPO DO DOCUMENTO",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 📚 Na Íntegra (Completo), 📄 Petição Inicial, 📋 Contestação, ⚖️ Sentença, 📜 Acórdão, 🔨 Decisão Interlocutória, 📝 Despacho, 💬 Parecer, 🔬 Laudo Pericial, 📤 Recurso, ✍️ Manifestação, ⚠️ Denúncia, 📎 Outro Documento",
            "linha": 478
          },
          {
            "rotulo": "TÍTULO / DESCRIÇÃO",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Ex: Sentença de 1º grau, Contestação do réu...",
            "linha": 479
          },
          {
            "rotulo": "CONTEÚDO DOS AUTOS (COLE AQUI O TEXTO COMPLETO)",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Cole aqui o conteúdo dos autos, petições, sentenças, movimentações...",
            "linha": 480
          }
        ],
        "acoes": [
          "Adicionar Documento",
          "Cancelar",
          "Salvar Processo",
          "Novo Processo",
          "Processar",
          "Pesquisar",
          "Eliminar Processo",
          "Importar Processos",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "PROCESSO (CNJ)",
          "CLIENTE",
          "ÁREA",
          "PRAZO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Abrir Novo Processo (Peticionamento)",
          "Gestão de Processos"
        ],
        "capturas": [
          "capturas/S-24.png"
        ],
        "secoesLinha": 459,
        "acoesLinha": 461,
        "colunasLinha": 463
      },
      {
        "id": "S-25",
        "titulo": "Processos · Adicionar Processo Existente",
        "linha": 486,
        "ancora": "s-25-processos-adicionar-processo-existente",
        "campos": [
          {
            "rotulo": "CLIENTE *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Selecione o cliente..., Bruno Bernardes (brunno.henrique.7@gmail.com), João Carlos Almeida (joao@demo.painel.adv.br), Ana Beatriz Ferreira (ana@demo.painel.adv.br), Pedro Henrique Costa (pedro@demo.painel.adv.br), Carla Mendes Oliveira (carla@demo.painel.adv.br), Maria da Silva Santos (maria@demo.painel.adv.br), Cliente Demo (cliente@demo.painel.adv.br)",
            "linha": 498
          },
          {
            "rotulo": "ADVOGADO RESPONSÁVEL *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Selecione o advogado..., Advogado Demo (advogado@demo.painel.adv.br)",
            "linha": 499
          },
          {
            "rotulo": "ORIGEM DO CLIENTE",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Advogado trouxe, Advocacia trouxe",
            "linha": 500
          },
          {
            "rotulo": "0000000-00.0000.0.00.0000",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 25",
            "linha": 501
          },
          {
            "rotulo": "SENHA (SEGREDO JUSTIÇA)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Opcional...",
            "linha": 502
          },
          {
            "rotulo": "DATA LIMITE",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 503
          },
          {
            "rotulo": "DESCRIÇÃO DO PRAZO (OPCIONAL)",
            "tipo": "text",
            "obrigatorio": "Indicado como opcional",
            "formato": "Placeholder · Ex: Contestação, Réplica, Recurso...",
            "linha": 504
          },
          {
            "rotulo": "TIPO DE HONORÁRIO *",
            "tipo": "select-one",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Opções · Contratual (Valor fixo), Êxito (% sobre causa)",
            "linha": 505
          },
          {
            "rotulo": "VALOR TOTAL (R$)",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · 0,00 · Mín. 0 · Incremento 0.01",
            "linha": 506
          },
          {
            "rotulo": "PARCELAS",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Incremento 1",
            "linha": 507
          },
          {
            "rotulo": "SIM",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 508
          },
          {
            "rotulo": "NÃO",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 509
          },
          {
            "rotulo": "ESTRATÉGIA DO PROCESSO ● IMPORTANTE PARA IA",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Descreva a estratégia: alegar nulidade, buscar acordo, contestar perícia...",
            "linha": 510
          },
          {
            "rotulo": "TIPO DO DOCUMENTO",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · 📚 Na Íntegra (Completo), 📄 Petição Inicial, 📋 Contestação, ⚖️ Sentença, 📜 Acórdão, 🔨 Decisão Interlocutória, 📝 Despacho, 💬 Parecer, 🔬 Laudo Pericial, 📤 Recurso, ✍️ Manifestação, ⚠️ Denúncia, 📎 Outro Documento",
            "linha": 511
          },
          {
            "rotulo": "TÍTULO / DESCRIÇÃO",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Ex: Sentença de 1º grau, Contestação do réu...",
            "linha": 512
          },
          {
            "rotulo": "CONTEÚDO DOS AUTOS (COLE AQUI O TEXTO COMPLETO)",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Cole aqui o conteúdo dos autos, petições, sentenças, movimentações...",
            "linha": 513
          }
        ],
        "acoes": [
          "Inserir Processo",
          "Adicionar Documento",
          "Cancelar",
          "Salvar Processo",
          "Novo Processo",
          "Processar",
          "Pesquisar",
          "Eliminar Processo",
          "Importar Processos",
          "Contratar Plano Real →"
        ],
        "colunas": [
          "PROCESSO (CNJ)",
          "CLIENTE",
          "ÁREA",
          "PRAZO",
          "STATUS",
          "AÇÕES"
        ],
        "secoes": [
          "Adicionar Processo Existente",
          "Gestão de Processos"
        ],
        "capturas": [
          "capturas/S-25.png"
        ],
        "secoesLinha": 490,
        "acoesLinha": 492,
        "colunasLinha": 494
      }
    ],
    "recorrentes": [
      "Acompanhamento",
      "Advogados",
      "Aprovações",
      "Assistentes",
      "Avisos",
      "Clientes",
      "Dashboard",
      "Dúvidas",
      "Financeiro",
      "Pesquisar Terceiros",
      "Processos",
      "Publicação",
      "Solicitações 1"
    ],
    "lacunas": [
      {
        "texto": "O painel de demonstração disponibiliza somente os dados e perfis de exemplo. Resultados de consulta externa, envio, aprovação, cobrança e novas gravações ficaram pendentes.",
        "linha": 535
      },
      {
        "texto": "Campos que dependem de seleção de registro ou de configuração do escritório ficam limitados ao conteúdo de exemplo.",
        "linha": 536
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 537
      }
    ]
  }
];
