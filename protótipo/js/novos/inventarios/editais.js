// Gerado de Sistemas/Analises por tools/gerar-inventarios-tonni.py.
window.TonniInventario = [
  {
    "id": "compras-gov-br",
    "nome": "Compras.gov.br",
    "fonte": "Sistemas/Analises/busca-de-editais/compras-gov-br/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Consulta detalhada",
        "linha": 18,
        "ancora": "p-01-consulta-detalhada",
        "campos": [
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 28
          },
          {
            "rotulo": "O que você procura?",
            "tipo": "search",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 512",
            "linha": 29
          }
        ],
        "acoes": [
          "Submit",
          "Pesquisar por voz",
          "Vire o card",
          "Gerenciar cookies",
          "Rejeitar cookies",
          "Aceitar cookies",
          "Abrir menu principal de navegação",
          "Portal de Compras do Governo Federal",
          "Contratações Pregão, Concorrência, Dispensa Eletrônica e Concurso",
          "Atas de Registro de Preço Encontre Atas de Registro de Preço vigentes.",
          "Sessão Pública",
          "Ata - Sessão Pública",
          "Gestão de Ata de Registro de Preço/SRP (legado)",
          "Intenção de Registro de Preço (legado)",
          "RDC Eletrônico",
          "Ata - RDC",
          "SICAF - CRC",
          "SICAF - Linha de Fornecimento - Material/Serviço",
          "SICAF - Restrição Contratar Administração Pública",
          "Certidão de Regularidade da Receita Federal e PGFN",
          "Certidão de Regularidade do TST",
          "Certidão de Regularidade do FGTS",
          "Relação de UASGs (Sisg e Não Sisg)",
          "Catálogo",
          "Planilhas - CATMAT e CATSER",
          "ACESSO À INFORMAÇÃO",
          "Comunicados",
          "Consulta Detalhada",
          "Capacite-se",
          "Institucional",
          "Eventos",
          "Legislação"
        ],
        "colunas": [],
        "secoes": [
          "Consulta Detalhada",
          "Consulta Detalhada de Compras Públicas",
          "CONTRATAÇÕES PELA NLLC",
          "LEI 8.666 \\| 10.520 \\| 12.462 \\| 14.133",
          "OUTRAS CONTRATAÇÕES",
          "OUTRAS CONSULTAS"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "S-01",
        "titulo": "Avisos de licitações do dia",
        "linha": 48,
        "ancora": "s-01-avisos-de-licitacoes-do-dia",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-01.png"
        ]
      },
      {
        "id": "S-02",
        "titulo": "Filtros de avisos",
        "linha": 58,
        "ancora": "s-02-filtros-de-avisos",
        "campos": [
          {
            "rotulo": "Número da Licitação",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 9",
            "linha": 66
          },
          {
            "rotulo": "Período de publicação · Início",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 67
          },
          {
            "rotulo": "Período de publicação · Fim",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 68
          },
          {
            "rotulo": "Objeto",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 30",
            "linha": 69
          },
          {
            "rotulo": "Convite",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 70
          },
          {
            "rotulo": "Tomada de Preço",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 71
          },
          {
            "rotulo": "Concorrência",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 72
          },
          {
            "rotulo": "Concurso",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 73
          },
          {
            "rotulo": "Pregão",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 74
          },
          {
            "rotulo": "RDC",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 75
          },
          {
            "rotulo": "Todas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 76
          },
          {
            "rotulo": "Concorrência",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 77
          },
          {
            "rotulo": "Concorrência SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 78
          },
          {
            "rotulo": "Concorrência Internacional",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 79
          },
          {
            "rotulo": "Concorrência Internacional SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 80
          },
          {
            "rotulo": "Concorrência Eletrônica",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 81
          },
          {
            "rotulo": "Todos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 82
          },
          {
            "rotulo": "Pregão Eletrônico SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 83
          },
          {
            "rotulo": "Pregão Eletrônico",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 84
          },
          {
            "rotulo": "Pregão Presencial SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 85
          },
          {
            "rotulo": "Pregão Presencial",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 86
          },
          {
            "rotulo": "Todos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 87
          },
          {
            "rotulo": "RDC Eletrônico SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 88
          },
          {
            "rotulo": "RDC Eletrônico",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 89
          },
          {
            "rotulo": "RDC Presencial SRP",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 90
          },
          {
            "rotulo": "RDC Presencial",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 91
          },
          {
            "rotulo": "Todos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 92
          },
          {
            "rotulo": "lstUf",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 93
          },
          {
            "rotulo": "lstMunicipio",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 94
          },
          {
            "rotulo": "lstUasg",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 95
          },
          {
            "rotulo": "Material",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 96
          },
          {
            "rotulo": "Catálogo",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 97
          },
          {
            "rotulo": "Nenhum (máximo 20 Materiais)",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 98
          },
          {
            "rotulo": "lstMaterial",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 99
          },
          {
            "rotulo": "Serviço",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 100
          },
          {
            "rotulo": "Catálogo",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 101
          },
          {
            "rotulo": "Nenhum (máximo 20 Serviços)",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 102
          },
          {
            "rotulo": "lstServico",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 103
          }
        ],
        "acoes": [
          "Selecionar",
          "Excluir",
          "Limpar",
          "OK"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-02.png"
        ],
        "acoesLinha": 62
      },
      {
        "id": "S-03",
        "titulo": "Pesquisa textual de editais",
        "linha": 109,
        "ancora": "s-03-pesquisa-textual-de-editais",
        "campos": [
          {
            "rotulo": "Texto/Termos a serem pesquisados",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Máx. de caracteres 100",
            "linha": 117
          },
          {
            "rotulo": "Objeto",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 118
          },
          {
            "rotulo": "Descrição Sumária",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 119
          },
          {
            "rotulo": "Descrição Completa",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 120
          },
          {
            "rotulo": "Período de publicação · Início",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 121
          },
          {
            "rotulo": "Período de publicação · Fim",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 122
          }
        ],
        "acoes": [
          "Limpar",
          "OK",
          "Pesquisa avançada"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-03.png"
        ],
        "acoesLinha": 113
      },
      {
        "id": "S-04",
        "titulo": "Pesquisa textual · Opções avançadas",
        "linha": 128,
        "ancora": "s-04-pesquisa-textual-opcoes-avancadas",
        "campos": [
          {
            "rotulo": "Texto/Termos a serem pesquisados",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Máx. de caracteres 100",
            "linha": 136
          },
          {
            "rotulo": "Objeto",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 137
          },
          {
            "rotulo": "Descrição Sumária",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 138
          },
          {
            "rotulo": "Descrição Completa",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 139
          },
          {
            "rotulo": "Período de publicação · Início",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 140
          },
          {
            "rotulo": "Período de publicação · Fim",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 10 · Formato exibido · dd/mm/aaaa",
            "linha": 141
          },
          {
            "rotulo": "Convite",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 142
          },
          {
            "rotulo": "Tomada de Preço",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 143
          },
          {
            "rotulo": "Concorrência",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 144
          },
          {
            "rotulo": "Concurso",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 145
          },
          {
            "rotulo": "Pregão",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 146
          },
          {
            "rotulo": "RDC",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 147
          },
          {
            "rotulo": "Todas",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 148
          },
          {
            "rotulo": "lstUf",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 149
          },
          {
            "rotulo": "lstMunicipio",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 150
          },
          {
            "rotulo": "lstUasg",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 151
          },
          {
            "rotulo": "Material",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 152
          },
          {
            "rotulo": "Catálogo",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 153
          },
          {
            "rotulo": "Nenhum (máximo 20 Materiais)",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 154
          },
          {
            "rotulo": "lstMaterial",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 155
          },
          {
            "rotulo": "Serviço",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 156
          },
          {
            "rotulo": "Catálogo",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 157
          },
          {
            "rotulo": "Nenhum (máximo 20 Serviços)",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 158
          },
          {
            "rotulo": "lstServico",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Seleção múltipla",
            "linha": 159
          }
        ],
        "acoes": [
          "Selecionar",
          "Excluir",
          "Limpar",
          "OK",
          "Pesquisa avançada"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-04.png"
        ],
        "acoesLinha": 132
      },
      {
        "id": "S-05",
        "titulo": "Resultado de licitações · Filtros de UF e órgão",
        "linha": 165,
        "ancora": "s-05-resultado-de-licitacoes-filtros-de-uf-e-orgao",
        "campos": [
          {
            "rotulo": "UF",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · AC - Acre, AL - Alagoas, AM - Amazonas, AP - Amapá, BA - Bahia, CE - Ceará, DF - Distrito Federal, ES - Espírito Santo, GO - Goiás, MA - Maranhão, MG - Minas Gerais, MS - Mato Grosso do Sul, MT - Mato Grosso, PA - Pará, PB - Paraíba, PE - Pernambuco, PI - Piauí, PR - Paraná, RJ - Rio de Janeiro, RN - Rio Grande do Norte, RO - Rondônia, RR - Roraima, RS - Rio Grande do Sul, SC - Santa Catarina, SE - Sergipe, SP - São Paulo, TO - Tocantins",
            "linha": 173
          },
          {
            "rotulo": "Órgão",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Opções · ..., 15.532.364/0001-90SSIST.SOCIAL PRESIDENTE VAR, 2A.AUDITORIA DA 3A.CJM/RS, AAM-DEFESA CIVIL DO AMAZONAS, AC - COORDENADORIA EST.DE PROT.E DEF.CIVIL, ACE-COLEGIO EST.DOM A.M.D.NODAY/PALMAS/TO, ACE-SECRETARIA DA EDUCAÇÃO DO ESTADO DO CEARÁ, ACETEP ASSOC. CENT. PUBL. DE EDUC. PROF., ADMINISTRAÇÃO DAS HIDROVIAS AMAZONIA ORIENTAL, ADMINISTRAÇÃO DAS HIDROVIAS DO NORDESTE, ADMINISTRAÇÃO DAS HIDROVIAS DO SÃO FRANCISCO, ADMINISTRAÇÃO DAS HIDROVIAS DO SUL, ADMINISTRAÇÃO DAS HIDROVIAS TOCANT E ARAGUAIA, ADMINISTRAÇÃO HIDROVIÁRIA AMAZÔNIA ORIENTAL, ADMINISTRAÇÃO HIDROVIÁRIA DA AMAZONIA OCID., ADMINISTRACAO REGIONAL DO OUTEIRO - PA, ADVOCACIA-GERAL DA UNIAO - AGU, ADVOCACIA-GERAL DA UNIAO AGU, AGENC.BRAS.GEST.DE FUNDOS GAR.E GARANTIAS S/A, AGENCIA DA GUARDA CIVIL METROPOLITANA GOIANIA, AGENCIA DE DEFESA AGROPECUARIA - PR, AGÊNCIA DE DEFESA AGROPECUÁRIA DE RORAIMA-RR, AGENCIA D · lista extensa no portal",
            "linha": 174
          },
          {
            "rotulo": "Uasg",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 6",
            "linha": 175
          },
          {
            "rotulo": "Nome ou parte do nome da UASG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 45",
            "linha": 176
          }
        ],
        "acoes": [
          "OK"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-05.png"
        ],
        "acoesLinha": 169
      },
      {
        "id": "S-06",
        "titulo": "Sessão pública · Critérios",
        "linha": 182,
        "ancora": "s-06-sessao-publica-criterios",
        "campos": [
          {
            "rotulo": "Modalidade *:",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Opções · Convite, Tomada de Preços, Concorrência, Concurso",
            "linha": 190
          },
          {
            "rotulo": "Tipo da Licitação:",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Opções · Todos, Menor Preço, Técnica, Técnica e Preço",
            "linha": 191
          },
          {
            "rotulo": "SRP:",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Opções · Todos, Sim, Não",
            "linha": 192
          },
          {
            "rotulo": "Situação da Licitação:",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Opções · Todos, Agendada, Agendada Suspensa, Habilitação Aberta, Habilitação Suspensa, Habilitação Encerrada, Recurso Habilitação, Técnica Aberta, Técnica Suspensa, Técnica Encerrada, Julgamento Técnica Aberta, Julgamento Técnica Suspensa, Julgamento Técnica Encerrada, Recurso Julgamento Técnica, Preço Aberto, Preço Suspenso, Preço Encerrado, Julgamento Aberto, Julgamento Suspenso, Julgamento Encerrado, Recurso Julgamento Preço, Homologada/Adjudicada, Deserta, Fracassada, Revogada, Anulada",
            "linha": 193
          },
          {
            "rotulo": "Descrição do Item:",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção",
            "linha": 194
          },
          {
            "rotulo": "contadorMotivoId",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Desabilitado",
            "linha": 195
          },
          {
            "rotulo": "UF:",
            "tipo": "select-one",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Opções · Todos, Acre, Alagoas, Amapá, Amazonas, Bahia, Ceará, Distrito Federal, Espírito Santo, Goiás, Maranhão, Minas Gerais, Mato Grosso, Mato Grosso do Sul, Pará, Paraíba, Paraná, Pernambuco, Piauí, Rio de Janeiro, Rio Grande do Norte, Rio Grande do Sul, Rondônia, Roraima, São Paulo, Santa Catarina, Sergipe, Tocantins",
            "linha": 196
          },
          {
            "rotulo": "Código da Uasg:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Máx. de caracteres 10",
            "linha": 197
          },
          {
            "rotulo": "Lista de UASG:",
            "tipo": "select-multiple",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Seleção múltipla multiple",
            "linha": 198
          },
          {
            "rotulo": "Número da licitação",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Máx. de caracteres 5",
            "linha": 199
          },
          {
            "rotulo": "Ano da licitação",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Máx. de caracteres 4",
            "linha": 200
          },
          {
            "rotulo": "Data prevista de abertura",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Máx. de caracteres 10",
            "linha": 201
          },
          {
            "rotulo": "Hora prevista de abertura",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Grupo · Critérios para Seleção · Máx. de caracteres 5",
            "linha": 202
          }
        ],
        "acoes": [
          "Limpar descricao",
          "Consultar",
          "Selecionar",
          "Excluir"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-06.png"
        ],
        "acoesLinha": 186
      },
      {
        "id": "S-07",
        "titulo": "Ata da sessão · Identificador",
        "linha": 208,
        "ancora": "s-07-ata-da-sessao-identificador",
        "campos": [
          {
            "rotulo": "Número identificador da ata · Parte 1",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 8",
            "linha": 216
          },
          {
            "rotulo": "Número identificador da ata · Parte 2",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 8",
            "linha": 217
          },
          {
            "rotulo": "Número identificador da ata · Parte 3",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 8",
            "linha": 218
          },
          {
            "rotulo": "Número identificador da ata · Parte 4",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 8",
            "linha": 219
          },
          {
            "rotulo": "Número identificador da ata · Parte 5",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Máx. de caracteres 8",
            "linha": 220
          }
        ],
        "acoes": [
          "Consultar Ata",
          "Limpar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-07.png"
        ],
        "acoesLinha": 212
      },
      {
        "id": "S-08",
        "titulo": "Resultado de pesquisa textual",
        "linha": 226,
        "ancora": "s-08-resultado-de-pesquisa-textual",
        "campos": [],
        "acoes": [
          "Clique para ver os itens ou para fazer o Download do Edital",
          "Clique para fazer o Download do Edital",
          "Voltar",
          "Histórico de eventos publicados"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/S-08.png"
        ],
        "acoesLinha": 230
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "O recorte cobre as consultas públicas ligadas à busca de editais e seus resultados. A disponibilidade varia conforme a modalidade e a origem da contratação.",
        "linha": 254
      },
      {
        "texto": "Participação, proposta, habilitação e a gestão da disputa dependem dos perfis autenticados do sistema.",
        "linha": 255
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 256
      }
    ]
  },
  {
    "id": "pncp",
    "nome": "Portal Nacional de Contratações Públicas (PNCP)",
    "fonte": "Sistemas/Analises/busca-de-editais/pncp/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Apresentação do PNCP",
        "linha": 18,
        "ancora": "p-01-apresentacao-do-pncp",
        "campos": [],
        "acoes": [
          "abrir menu de navegação",
          "Serviços mais acessados do Gov.br",
          "Serviços em destaque do Gov.br",
          "Copiar o link da página",
          "Redefinir Cookies",
          "Sobre o PNCP",
          "Conheça o PNCP",
          "Área de Trabalho",
          "Passo a passo",
          "Mais Comunicados",
          "Mais Notícias",
          "WEBINAR Portal de Dados Abertos e Novo PNCP em Números 25/5/26",
          "Mais Eventos",
          "Denúncia",
          "Solicitação",
          "Sugestão",
          "Elogio",
          "Compartilhe no Whatsapp",
          "Compartilhe no X",
          "Compartilhe no Linkedin",
          "Creative Commons Atribuição-SemDerivações 3.0 Não Adaptada"
        ],
        "colunas": [],
        "secoes": [
          "Portal Nacional de Contratações Públicas - PNCP",
          "RECURSOS DO PNCP",
          "Plano de Contratações Anual - PCA",
          "Intenção de Registo de Preço - IRP",
          "Contratações",
          "Painel PNCP em Números",
          "Dados Abertos",
          "ACESSE RAPIDAMENTE",
          "Integre sua plataforma ao PNCP",
          "Sistemas Federais de Logística Pública Integrados ao PNCP",
          "COMUNICADOS",
          "Nº 13/26 - Uso indevido do nome do PNCP em mensagens eletrônicas que simulam procedimentos institucionais.",
          "Nº 12/26 — Novidade no PNCP: páginas de busca serão atualizadas na quarta-feira (25/11)",
          "NOTÍCIAS",
          "Inscrições abertas para a décima primeira edição do encontro nacional da Rede de Parcerias promovido pelo Ministério da Gestão",
          "Portal Nacional de Contratações Públicas alinha Histórico e Arquivos com informações que aumentam transparência",
          "EVENTOS",
          "Portal de Dados Abertos e Novo PNCP em Números",
          "Desafios e soluções para uma estratégia nacional de contratações públicas sustentáveis",
          "Atendimento e Suporte",
          "Canais Fala BR",
          "Links de compartilhamento em redes sociais"
        ],
        "capturas": [
          "capturas/entrada-publica.png"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24
      },
      {
        "id": "P-02",
        "titulo": "Tentativa de abrir o detalhe do edital · Carregamento",
        "linha": 32,
        "ancora": "p-02-tentativa-de-abrir-o-detalhe-do-edital-carregamento",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 40
          }
        ],
        "acoes": [
          "Menu principal",
          "Pesquisar",
          "Entrar",
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [
          "capturas/P-02.png"
        ],
        "acoesLinha": 36
      },
      {
        "id": "S-01",
        "titulo": "Editais e avisos · Pesquisa pública",
        "linha": 60,
        "ancora": "s-01-editais-e-avisos-pesquisa-publica",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 70
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 71
          },
          {
            "rotulo": "A Receber/Recebendo Proposta",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 72
          },
          {
            "rotulo": "Em Julgamento/Propostas Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 73
          },
          {
            "rotulo": "Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 74
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 75
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 76
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 77
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 78
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 79
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 80
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 81
          },
          {
            "rotulo": "Item Sigiloso",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 82
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 83
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 84
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 85
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Editais e Avisos de Contratações A Receber/Recebendo Propostas"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 64,
        "acoesLinha": 66
      },
      {
        "id": "S-02",
        "titulo": "Editais encerrados · Pesquisa por palavra-chave",
        "linha": 91,
        "ancora": "s-02-editais-encerrados-pesquisa-por-palavra-chave",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 101
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 102
          },
          {
            "rotulo": "A Receber/Recebendo Proposta",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 103
          },
          {
            "rotulo": "Em Julgamento/Propostas Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 104
          },
          {
            "rotulo": "Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 105
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 106
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 107
          },
          {
            "rotulo": "Ano da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 108
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 109
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 110
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 111
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 112
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 113
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 114
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 115
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 116
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 117
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 118
          },
          {
            "rotulo": "Amparos Legais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 119
          },
          {
            "rotulo": "Modos de Disputa",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 120
          },
          {
            "rotulo": "Critério de Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 121
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 122
          },
          {
            "rotulo": "Item Sigiloso",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 123
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 124
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 125
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 126
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Editais e Avisos de Contratações Encerradas"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 95,
        "acoesLinha": 97
      },
      {
        "id": "S-03",
        "titulo": "Editais e avisos · Filtros avançados",
        "linha": 132,
        "ancora": "s-03-editais-e-avisos-filtros-avancados",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 142
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 143
          },
          {
            "rotulo": "A Receber/Recebendo Proposta",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 144
          },
          {
            "rotulo": "Em Julgamento/Propostas Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 145
          },
          {
            "rotulo": "Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 146
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 147
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 148
          },
          {
            "rotulo": "Ano da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 149
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 150
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 151
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 152
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 153
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 154
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 155
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 156
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 157
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 158
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 159
          },
          {
            "rotulo": "Amparos Legais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 160
          },
          {
            "rotulo": "Modos de Disputa",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 161
          },
          {
            "rotulo": "Critério de Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 162
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 163
          },
          {
            "rotulo": "Item Sigiloso",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 164
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 165
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 166
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 167
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Editais e Avisos de Contratações A Receber/Recebendo Propostas"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 136,
        "acoesLinha": 138
      },
      {
        "id": "S-04",
        "titulo": "Editais e avisos · Esferas",
        "linha": 173,
        "ancora": "s-04-editais-e-avisos-esferas",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 183
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 184
          },
          {
            "rotulo": "A Receber/Recebendo Proposta",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 185
          },
          {
            "rotulo": "Em Julgamento/Propostas Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 186
          },
          {
            "rotulo": "Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 187
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 188
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 189
          },
          {
            "rotulo": "Ano da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 190
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 191
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 192
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 193
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 194
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 195
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Distrital, Estadual, Federal, Municipal, Não se aplica",
            "linha": 196
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 197
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 198
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 199
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 200
          },
          {
            "rotulo": "Amparos Legais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 201
          },
          {
            "rotulo": "Modos de Disputa",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 202
          },
          {
            "rotulo": "Critério de Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 203
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 204
          },
          {
            "rotulo": "Item Sigiloso",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 205
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 206
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 207
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 208
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Editais e Avisos de Contratações A Receber/Recebendo Propostas"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 177,
        "acoesLinha": 179
      },
      {
        "id": "S-05",
        "titulo": "Editais e avisos · Modalidades",
        "linha": 214,
        "ancora": "s-05-editais-e-avisos-modalidades",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 224
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 225
          },
          {
            "rotulo": "A Receber/Recebendo Proposta",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 226
          },
          {
            "rotulo": "Em Julgamento/Propostas Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 227
          },
          {
            "rotulo": "Encerradas",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 228
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 229
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 230
          },
          {
            "rotulo": "Ano da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 231
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Opções · Chamada pública, Concorrência - Eletrônica, Concorrência - Presencial, Concorrência – Eletrônica Internacional, Concorrência – Presencial Internacional, Concurso, Credenciamento, Diálogo Competitivo, Dispensa, Inaplicabilidade da Licitação, Inexigibilidade, Leilão - Eletrônico, Leilão - Presencial, Manifestação de Interesse, Pré-qualificação, Pregão - Eletrônico, Pregão - Presencial, Pregão – Eletrônico Internacional, Pregão – Presencial Internacional",
            "linha": 232
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 233
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 234
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 235
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 236
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 237
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 238
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 239
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 240
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 241
          },
          {
            "rotulo": "Amparos Legais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 242
          },
          {
            "rotulo": "Modos de Disputa",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 243
          },
          {
            "rotulo": "Critério de Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 244
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 245
          },
          {
            "rotulo": "Item Sigiloso",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 246
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 247
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 248
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 249
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Editais"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Editais e Avisos de Contratações A Receber/Recebendo Propostas"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 218,
        "acoesLinha": 220
      },
      {
        "id": "S-06",
        "titulo": "Atas de Registro de Preços · Pesquisa",
        "linha": 255,
        "ancora": "s-06-atas-de-registro-de-precos-pesquisa",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 265
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 266
          },
          {
            "rotulo": "Vigentes",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 267
          },
          {
            "rotulo": "Não vigentes",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 268
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 269
          },
          {
            "rotulo": "Ano da Ata de Registro de Preço",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 270
          },
          {
            "rotulo": "Permite Adesão",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 271
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 272
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 273
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 274
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 275
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 276
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 277
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 278
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 279
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 280
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 281
          },
          {
            "rotulo": "Amparos Legais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 282
          },
          {
            "rotulo": "Modos de Disputa",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 283
          },
          {
            "rotulo": "Partes Envolvidas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 284
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 285
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 286
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Atas"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Atas de Registro de Preços Vigentes"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 259,
        "acoesLinha": 261
      },
      {
        "id": "S-07",
        "titulo": "Contratos · Pesquisa",
        "linha": 292,
        "ancora": "s-07-contratos-pesquisa",
        "campos": [
          {
            "rotulo": "Texto da pesquisa",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Buscar no PNCP · Máx. de caracteres 128",
            "linha": 302
          },
          {
            "rotulo": "Palavra-chave",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Digite um termo para pesquisar · Máx. de caracteres 128",
            "linha": 303
          },
          {
            "rotulo": "Vigentes",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "Marcado inicialmente",
            "linha": 304
          },
          {
            "rotulo": "Não vigentes",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 305
          },
          {
            "rotulo": "Todos",
            "tipo": "radio",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 306
          },
          {
            "rotulo": "Tipos de Instrumento Convocatório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 307
          },
          {
            "rotulo": "Modalidades da Contratação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 308
          },
          {
            "rotulo": "Tipos de contrato",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 309
          },
          {
            "rotulo": "Órgãos",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 310
          },
          {
            "rotulo": "Unidades",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 311
          },
          {
            "rotulo": "UFs",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 312
          },
          {
            "rotulo": "Municípios",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 313
          },
          {
            "rotulo": "Esferas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 314
          },
          {
            "rotulo": "Poderes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 315
          },
          {
            "rotulo": "Fontes/Plataformas",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 316
          },
          {
            "rotulo": "Emenda Parlamentar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 317
          },
          {
            "rotulo": "Fornecedores/Arrematantes",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 318
          },
          {
            "rotulo": "Nota Fiscal Eletrônica",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 319
          },
          {
            "rotulo": "Normativos Base",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 320
          },
          {
            "rotulo": "Ordenar por:",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 321
          },
          {
            "rotulo": "Campo sem rótulo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 322
          }
        ],
        "acoes": [
          "Portal Nacional de Contratações Públicas",
          "Ir para a página inicial do PNCP",
          "Contratos"
        ],
        "colunas": [],
        "secoes": [
          "Contratações",
          "Contratos Vigentes"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 296,
        "acoesLinha": 298
      }
    ],
    "recorrentes": [
      "1",
      "2",
      "3",
      "4",
      "5",
      "6",
      "7",
      "999",
      "Abrir Tooltip",
      "Atas de Registro de Preços",
      "Busca avançada",
      "Buscar",
      "Contratos",
      "Editais e Avisos de Contratações",
      "Entrar",
      "Gerar Arquivo de Resultados (.csv)",
      "Gerar Arquivo de Resultados (.xlsx)",
      "Imprimir Resultados",
      "Ir para o topo",
      "Limpar",
      "Menu principal",
      "Pesquisar",
      "Página anterior",
      "Página seguinte",
      "Páginas posteriores"
    ],
    "lacunas": [
      {
        "texto": "A análise cobre a consulta pública e as áreas relacionadas de atas e contratos. Publicação, manutenção de registros e operações dos sistemas de origem exigem acesso próprio.",
        "linha": 344
      },
      {
        "texto": "A disponibilidade de anexos, itens e histórico varia por contratação. Resultados são dinâmicos e a análise preserva uma amostra para cada estado visitado.",
        "linha": 345
      },
      {
        "texto": "Distrital, Estadual, Federal, Municipal e Não se aplica foram opções observadas no filtro Esferas. A carga das abas de detalhe do edital ficou pendente nas amostras consultadas.",
        "linha": 346
      },
      {
        "texto": "O detalhe de alguns editais permaneceu em carregamento. As abas desse estado ficam pendentes quando o registro não abre.",
        "linha": 347
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 348
      }
    ]
  },
  {
    "id": "portal-de-compras-publicas",
    "nome": "Portal de Compras Públicas",
    "fonte": "Sistemas/Analises/busca-de-editais/portal-de-compras-publicas/analise.md",
    "telas": [
      {
        "id": "S-01",
        "titulo": "Pesquisa · UF",
        "linha": 35,
        "ancora": "s-01-pesquisa-uf",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 45
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 46
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 47
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 48
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 49
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 50
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 51
          },
          {
            "rotulo": "Buscar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 52
          }
        ],
        "acoes": [
          "Busca Avançada",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 35520",
          "Próxima página",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-01.png"
        ],
        "secoesLinha": 39,
        "acoesLinha": 41
      },
      {
        "id": "S-02",
        "titulo": "Busca avançada",
        "linha": 58,
        "ancora": "s-02-busca-avancada",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 68
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 69
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 70
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 71
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 72
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 73
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 74
          },
          {
            "rotulo": "Modalidade",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 75
          },
          {
            "rotulo": "Realização",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 76
          },
          {
            "rotulo": "Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 77
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 78
          }
        ],
        "acoes": [
          "Status",
          "Modalidade",
          "Realização",
          "Julgamento",
          "Período",
          "Fechar busca avançada",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 35520",
          "Próxima página",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-02.png"
        ],
        "secoesLinha": 62,
        "acoesLinha": 64
      },
      {
        "id": "S-03",
        "titulo": "Ordenação de resultados",
        "linha": 84,
        "ancora": "s-03-ordenacao-de-resultados",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 94
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 95
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 96
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 97
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 98
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 99
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 100
          }
        ],
        "acoes": [
          "Busca Avançada",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 35520",
          "Próxima página",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-03.png"
        ],
        "secoesLinha": 88,
        "acoesLinha": 90
      },
      {
        "id": "S-04",
        "titulo": "Processos exclusivos para ME",
        "linha": 106,
        "ancora": "s-04-processos-exclusivos-para-me",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 116
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 117
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 118
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 119
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 120
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 121
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 122
          }
        ],
        "acoes": [
          "Busca Avançada",
          "FAZER LOGIN",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-04.png"
        ],
        "secoesLinha": 110,
        "acoesLinha": 112
      },
      {
        "id": "S-05",
        "titulo": "Filtro de baixa concorrência",
        "linha": 128,
        "ancora": "s-05-filtro-de-baixa-concorrencia",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 138
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 139
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 140
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 141
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 142
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 143
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 144
          }
        ],
        "acoes": [
          "Busca Avançada",
          "FAZER LOGIN",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-05.png"
        ],
        "secoesLinha": 132,
        "acoesLinha": 134
      },
      {
        "id": "S-06",
        "titulo": "Detalhe de processo de exemplo",
        "linha": 150,
        "ancora": "s-06-detalhe-de-processo-de-exemplo",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 160
          },
          {
            "rotulo": "Buscar documento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 161
          },
          {
            "rotulo": "Buscar item",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 162
          },
          {
            "rotulo": "Buscar no andamento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 163
          }
        ],
        "acoes": [
          "Fazer cadastro",
          "Compartilhar",
          "ESCLARECIMENTO",
          "IMPUGNAÇÃO",
          "Processo",
          "Fornecedores",
          "Baixar EDITAL DE CREDENCIAMENTO Nº 001_2026_SEMSA_PMPG.pdf",
          "Baixar Pedidos de Impugnação",
          "Baixar Pedidos de Impugnação - IMPUGNAÇAO_disp_SEMD_Porto_Alegre_RS.pdf",
          "Baixar Termo de Cancelamento",
          "Ver mais",
          "FAZER LOGIN",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Constitui-se objeto do presente Edital realizar o credenciamento das Organizações da Sociedade Civil (OSC) estatutariamente voltadas à promoção da saúde, com vistas a formalizar possíveis e futuras pa",
          "Informações",
          "Datas",
          "Documentos",
          "EDITAL DE CREDENCIAMENTO Nº 001_2026_SEMSA_PMPG.pdf",
          "Pedidos de Impugnação",
          "Pedidos de Impugnação - IMPUGNAÇAO_disp_SEMD_Porto_Alegre_RS.pdf",
          "Termo de Cancelamento",
          "Itens",
          "Andamento do processo",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Processos",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-06.png"
        ],
        "secoesLinha": 154,
        "acoesLinha": 156
      },
      {
        "id": "S-07",
        "titulo": "Busca avançada · Status",
        "linha": 169,
        "ancora": "s-07-busca-avancada-status",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 179
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 180
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 181
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 182
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 183
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 184
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 185
          },
          {
            "rotulo": "Modalidade",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 186
          },
          {
            "rotulo": "Realização",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 187
          },
          {
            "rotulo": "Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 188
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 189
          },
          {
            "rotulo": "Buscar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 190
          }
        ],
        "acoes": [
          "Status",
          "Modalidade",
          "Realização",
          "Julgamento",
          "Período",
          "Fechar busca avançada",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 35520",
          "Próxima página",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-07.png"
        ],
        "secoesLinha": 173,
        "acoesLinha": 175
      },
      {
        "id": "S-08",
        "titulo": "Busca avançada · Período",
        "linha": 196,
        "ancora": "s-08-busca-avancada-periodo",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 206
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 207
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 208
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 209
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 210
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 211
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 212
          },
          {
            "rotulo": "Modalidade",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 213
          },
          {
            "rotulo": "Realização",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 214
          },
          {
            "rotulo": "Julgamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 215
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 216
          },
          {
            "rotulo": "Data inicial",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 217
          },
          {
            "rotulo": "Data final",
            "tipo": "date",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 218
          }
        ],
        "acoes": [
          "Status",
          "Modalidade",
          "Realização",
          "Julgamento",
          "Período",
          "Fechar busca avançada",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 35520",
          "Próxima página",
          "Abertura",
          "Publicação",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-08.png"
        ],
        "secoesLinha": 200,
        "acoesLinha": 202
      },
      {
        "id": "S-09",
        "titulo": "Busca por objeto",
        "linha": 224,
        "ancora": "s-09-busca-por-objeto",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 234
          },
          {
            "rotulo": "Objeto:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Termo ou palavra-passe · Máx. de caracteres 251",
            "linha": 235
          },
          {
            "rotulo": "Processo:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Número do processo · Máx. de caracteres 25",
            "linha": 236
          },
          {
            "rotulo": "Órgão:",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Placeholder · Nome do comprador · Máx. de caracteres 100",
            "linha": 237
          },
          {
            "rotulo": "UF",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 238
          },
          {
            "rotulo": "Município",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Desabilitado",
            "linha": 239
          },
          {
            "rotulo": "Ordenar",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 240
          }
        ],
        "acoes": [
          "Limpar",
          "Busca Avançada",
          "Remover filtro Objeto",
          "Página anterior",
          "Página 1",
          "Página 2",
          "Página 3",
          "Página 4",
          "Página 5",
          "Página 2902",
          "Próxima página",
          "FAZER LOGIN",
          "ACESSAR PROCESSO",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Pesquisa de Processos",
          "Processos",
          "Filtros ativos:",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-09.png"
        ],
        "secoesLinha": 228,
        "acoesLinha": 230
      },
      {
        "id": "S-10",
        "titulo": "Processo de obras · Gramado",
        "linha": 246,
        "ancora": "s-10-processo-de-obras-gramado",
        "campos": [
          {
            "rotulo": "Interruptor do cabeçalho sem rótulo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 256
          },
          {
            "rotulo": "Buscar documento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 257
          },
          {
            "rotulo": "Buscar item",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 258
          },
          {
            "rotulo": "Buscar no andamento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 259
          }
        ],
        "acoes": [
          "Fazer cadastro",
          "Compartilhar",
          "Quero participar desse processo",
          "ESCLARECIMENTO",
          "IMPUGNAÇÃO",
          "Processo",
          "Fornecedores",
          "Baixar EDITAL202618.pdf",
          "Baixar ANEXO II - TR - Requalificacao Av. das Hortensias.pdf",
          "Baixar ANEXO III - ETP - Requalificacao Av. das Hortensias.pdf",
          "Baixar ANEXO IV - Anteprojeto - Requalificacao Av das Hortênsias.zip",
          "Baixar ANEXO VI - Planilha Orç e Cronograma - Requalificacao Av. das Hortensias.zip",
          "Baixar Documentos Fase Preparatória - Concorrência 18-26.zip",
          "Ver mais",
          "FAZER LOGIN",
          "instagram",
          "facebook",
          "youtube",
          "linkedin",
          "tiktok",
          "whatsapp"
        ],
        "colunas": [],
        "secoes": [
          "Aviso de licitações",
          "Contratação Integrada de empresa responsável pela elaboração do projeto básico, projetos executivos e execução das obras de reforma e requalificação da infraestrutura urbana da Avenida das Hortênsias,",
          "Informações",
          "Datas",
          "Documentos",
          "EDITAL202618.pdf",
          "ANEXO II - TR - Requalificacao Av. das Hortensias.pdf",
          "ANEXO III - ETP - Requalificacao Av. das Hortensias.pdf",
          "ANEXO IV - Anteprojeto - Requalificacao Av das Hortênsias.zip",
          "ANEXO VI - Planilha Orç e Cronograma - Requalificacao Av. das Hortensias.zip",
          "Documentos Fase Preparatória - Concorrência 18-26.zip",
          "Itens",
          "Andamento do processo",
          "Nossas soluções premiadas",
          "Central de atendimento",
          "Processos",
          "Sociedade",
          "Fornecedor",
          "Marketplace",
          "Novidades",
          "Atendimento",
          "Sobre nós",
          "Área do usuário"
        ],
        "capturas": [
          "capturas/S-10.png"
        ],
        "secoesLinha": 250,
        "acoesLinha": 252
      }
    ],
    "recorrentes": [
      "Aprenda",
      "Atendimento",
      "ATIVAR ALERTAS",
      "Baixa concorrência",
      "Buscar",
      "Comprador",
      "CRIE SUA CONTA",
      "DEMAIS REGIÕES",
      "Exclusivo ME",
      "FAZER LOGIN",
      "Fechar",
      "Marketplace",
      "Município",
      "Ordenar",
      "Recebendo propostas",
      "Sobre nós",
      "Todos",
      "UF"
    ],
    "lacunas": [
      {
        "texto": "O inventário cobre os fluxos públicos de busca e detalhamento. Cadastro, envio de documentos, propostas e acompanhamento autenticado exigem um perfil de fornecedor ou comprador.",
        "linha": 281
      },
      {
        "texto": "Itens, arquivos, fornecedores e andamento dependem do processo selecionado.",
        "linha": 282
      },
      {
        "texto": "Campos condicionais que dependem de perfis, registros, permissões ou integrações adicionais precisam ser conferidos no cenário correspondente.",
        "linha": 283
      }
    ]
  }
];
