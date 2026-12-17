// Gerado de Sistemas/Analises por tools/gerar-inventarios-tonni.py.
window.TonniInventario = [
  {
    "id": "be-focus",
    "nome": "Be-Focus",
    "fonte": "Sistemas/Analises/oticas/be-focus/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Apresentação e preços",
        "linha": 75,
        "ancora": "p-01",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Opcional anunciado",
            "linha": 85
          },
          {
            "rotulo": "Email",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "Campo de contato",
            "linha": 86
          },
          {
            "rotulo": "Phone",
            "tipo": "telefone",
            "obrigatorio": "Não indicada",
            "formato": "Campo de contato",
            "linha": 87
          }
        ],
        "acoes": [
          "Try the demo",
          "Start 14-day Trial",
          "Contact me"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 79,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Guided product tour",
        "linha": 91,
        "ancora": "p-02",
        "campos": [],
        "acoes": [
          "Enter with guided tour",
          "Enter the demo",
          "Show me in the demo",
          "Sign up"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 95,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Daily Overview",
        "linha": 101,
        "ancora": "s-01",
        "campos": [
          {
            "rotulo": "Orders waiting / urgent",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 113
          },
          {
            "rotulo": "Low Stock Products",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 114
          },
          {
            "rotulo": "Today's Appointments",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 115
          },
          {
            "rotulo": "Follow-ups",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 116
          }
        ],
        "acoes": [
          "Abrir pedido",
          "Abrir cliente",
          "Atualizar status de tarefa",
          "Abrir produtos"
        ],
        "colunas": [],
        "secoes": [
          "Daily Overview",
          "Pedidos urgentes",
          "Agenda",
          "Tarefas",
          "Estoque mínimo"
        ],
        "capturas": [],
        "secoesLinha": 105,
        "acoesLinha": 107,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "App navigation · More",
        "linha": 120,
        "ancora": "s-02",
        "campos": [],
        "acoes": [
          "Dashboard",
          "Customer record",
          "CRM",
          "Service & Repairs",
          "Sales & Orders Center",
          "Inventory",
          "Suppliers",
          "Accounting",
          "Expenses",
          "Reports",
          "Calendar",
          "Reminders",
          "Notes",
          "Staff",
          "Attendance",
          "Settings",
          "Contact"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 124,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Customer Directory",
        "linha": 130,
        "ancora": "s-03",
        "campos": [
          {
            "rotulo": "Search name, ID or phone…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 140
          }
        ],
        "acoes": [
          "New Customer",
          "Archive",
          "Abrir ficha"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 134,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-04",
        "titulo": "Add New Customer",
        "linha": 144,
        "ancora": "s-04",
        "campos": [
          {
            "rotulo": "First Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 152
          },
          {
            "rotulo": "Last Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 153
          },
          {
            "rotulo": "ID Number",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 154
          },
          {
            "rotulo": "File No. (old)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Uso interno",
            "linha": 155
          },
          {
            "rotulo": "Sex",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 156
          },
          {
            "rotulo": "Date of Birth",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 157
          },
          {
            "rotulo": "Age",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Calculada",
            "linha": 158
          },
          {
            "rotulo": "Profession",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 159
          },
          {
            "rotulo": "Mobile",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 160
          },
          {
            "rotulo": "Home Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 161
          },
          {
            "rotulo": "Other Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 162
          },
          {
            "rotulo": "Work Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 163
          },
          {
            "rotulo": "Email",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 164
          },
          {
            "rotulo": "City",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Autocompletar",
            "linha": 165
          },
          {
            "rotulo": "Street",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Pede cidade primeiro",
            "linha": 166
          },
          {
            "rotulo": "Neighborhood",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 167
          },
          {
            "rotulo": "Zip Code",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 168
          },
          {
            "rotulo": "Workplace",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 169
          },
          {
            "rotulo": "Health Fund",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 170
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 171
          },
          {
            "rotulo": "Next Exam Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 172
          },
          {
            "rotulo": "VIP Customer",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 173
          },
          {
            "rotulo": "SMS Consent",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 174
          },
          {
            "rotulo": "General Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 175
          }
        ],
        "acoes": [
          "Create Customer",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 148,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-05",
        "titulo": "Customer record · Resumo",
        "linha": 179,
        "ancora": "s-05",
        "campos": [
          {
            "rotulo": "Dados do cliente",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 191
          },
          {
            "rotulo": "Último pedido",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 192
          },
          {
            "rotulo": "Observação resumida",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 193
          }
        ],
        "acoes": [
          "Start Visit",
          "New Exam",
          "All exams",
          "Orders",
          "Call",
          "WhatsApp",
          "Email",
          "Sale",
          "Book Appointment"
        ],
        "colunas": [],
        "secoes": [
          "Documents",
          "Previous Exams",
          "Orders & Purchases",
          "Service & Repairs",
          "Clinical Notes",
          "Old Glasses",
          "Referrals",
          "Reminders",
          "New Exam"
        ],
        "capturas": [],
        "secoesLinha": 183,
        "acoesLinha": 185,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-06",
        "titulo": "Customer record · Previous Exams",
        "linha": 197,
        "ancora": "s-06",
        "campos": [
          {
            "rotulo": "Tipo de exame",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "All / Glasses / Contact lenses / Binocular / Eye health",
            "linha": 209
          },
          {
            "rotulo": "PD",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 210
          },
          {
            "rotulo": "PD near",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 211
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 212
          },
          {
            "rotulo": "Reason for Visit",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 213
          },
          {
            "rotulo": "Conclusions",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 214
          }
        ],
        "acoes": [
          "Prescription trend over time",
          "Edit Exam",
          "Print Prescription",
          "Print clinical report",
          "Full Exam Summary",
          "Referral Letter",
          "Delete Exam"
        ],
        "colunas": [
          "Olho",
          "Acuidade sem correção",
          "SPH",
          "CYL",
          "AXIS",
          "Acuidade com correção"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 201,
        "acoesLinha": 203,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-07",
        "titulo": "Customer record · Documents",
        "linha": 218,
        "ancora": "s-07",
        "campos": [
          {
            "rotulo": "Search by document number…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 230
          }
        ],
        "acoes": [
          "Upload Document"
        ],
        "colunas": [],
        "secoes": [
          "Uploaded Documents",
          "Issued documents"
        ],
        "capturas": [],
        "secoesLinha": 222,
        "acoesLinha": 224,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-08",
        "titulo": "Customer record · Select exam type",
        "linha": 234,
        "ancora": "s-08",
        "campos": [
          {
            "rotulo": "Exam type",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Glasses Fitting / Contact Lens Fitting / Binocular Tests / Eye Health",
            "linha": 244
          }
        ],
        "acoes": [
          "Selecionar tipo",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 238,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-09",
        "titulo": "Glasses Fitting · Identificação, histórico e motivo",
        "linha": 248,
        "ancora": "s-09",
        "campos": [
          {
            "rotulo": "Exam Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 258
          },
          {
            "rotulo": "Optometrist Name",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 259
          },
          {
            "rotulo": "Prescription valid until",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 260
          },
          {
            "rotulo": "Clinical Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "Condições, medicações ou alergias",
            "linha": 261
          },
          {
            "rotulo": "Pre-Exam Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 262
          },
          {
            "rotulo": "Reason for Visit",
            "tipo": "texto e atalhos",
            "obrigatorio": "Não indicada",
            "formato": "Consulta de rotina / visão turva / cefaleia / olho seco / lentes de contato / óculos quebrado / perto / longe / encaminhamento",
            "linha": 263
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 264
          },
          {
            "rotulo": "Import data from file",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "PDF, imagem ou Excel",
            "linha": 265
          }
        ],
        "acoes": [
          "Copy from previous exam (Ctrl/Cmd+Shift+C)",
          "Show notes history",
          "Select eye",
          "Back to Customer Record"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 252,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-10",
        "titulo": "Glasses Fitting · Objective refraction",
        "linha": 269,
        "ancora": "s-10",
        "campos": [
          {
            "rotulo": "Autorefractor · Right eye (OD) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 279
          },
          {
            "rotulo": "Autorefractor · Right eye (OD) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 280
          },
          {
            "rotulo": "Autorefractor · Right eye (OD) · Cylinder axis (0–180°)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 281
          },
          {
            "rotulo": "Autorefractor · Left eye (OE) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 282
          },
          {
            "rotulo": "Autorefractor · Left eye (OE) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 283
          },
          {
            "rotulo": "Autorefractor · Left eye (OE) · Cylinder axis (0–180°)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 284
          },
          {
            "rotulo": "Retinoscopy · Right eye (OD) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 285
          },
          {
            "rotulo": "Retinoscopy · Right eye (OD) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 286
          },
          {
            "rotulo": "Retinoscopy · Right eye (OD) · Cylinder axis (0–180°)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 287
          },
          {
            "rotulo": "Retinoscopy · Left eye (OE) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 288
          },
          {
            "rotulo": "Retinoscopy · Left eye (OE) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 289
          },
          {
            "rotulo": "Retinoscopy · Left eye (OE) · Cylinder axis (0–180°)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 290
          }
        ],
        "acoes": [
          "Open tests"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 273,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-11",
        "titulo": "Glasses Fitting · Subjective refraction & prescription",
        "linha": 294,
        "ancora": "s-11",
        "campos": [
          {
            "rotulo": "Right eye (OD) · Distance visual acuity without correction",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "6/x",
            "linha": 304
          },
          {
            "rotulo": "Right eye (OD) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Incrementos de 0,25 visíveis",
            "linha": 305
          },
          {
            "rotulo": "Right eye (OD) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Incrementos de 0,25 visíveis",
            "linha": 306
          },
          {
            "rotulo": "Right eye (OD) · Cylinder axis",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "0–180°",
            "linha": 307
          },
          {
            "rotulo": "Right eye (OD) · Prism",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Δ",
            "linha": 308
          },
          {
            "rotulo": "Right eye (OD) · Prism base direction",
            "tipo": "texto / seletor",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 309
          },
          {
            "rotulo": "Right eye (OD) · Visual acuity with correction",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "6/x",
            "linha": 310
          },
          {
            "rotulo": "Right eye (OD) · Near addition (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 311
          },
          {
            "rotulo": "Right eye (OD) · Intermediate / working addition (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 312
          },
          {
            "rotulo": "Right eye (OD) · Near visual acuity",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Jaeger",
            "linha": 313
          },
          {
            "rotulo": "Left eye (OE) · Distance visual acuity without correction",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "6/x",
            "linha": 314
          },
          {
            "rotulo": "Left eye (OE) · Sphere (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Incrementos de 0,25 visíveis",
            "linha": 315
          },
          {
            "rotulo": "Left eye (OE) · Cylinder (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Incrementos de 0,25 visíveis",
            "linha": 316
          },
          {
            "rotulo": "Left eye (OE) · Cylinder axis",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "0–180°",
            "linha": 317
          },
          {
            "rotulo": "Left eye (OE) · Prism",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "Δ",
            "linha": 318
          },
          {
            "rotulo": "Left eye (OE) · Prism base direction",
            "tipo": "texto / seletor",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 319
          },
          {
            "rotulo": "Left eye (OE) · Visual acuity with correction",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "6/x",
            "linha": 320
          },
          {
            "rotulo": "Left eye (OE) · Near addition (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 321
          },
          {
            "rotulo": "Left eye (OE) · Intermediate / working addition (D)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 322
          },
          {
            "rotulo": "Left eye (OE) · Near visual acuity",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Jaeger",
            "linha": 323
          }
        ],
        "acoes": [
          "Increase by 0.25",
          "Decrease by 0.25",
          "Mark field colour",
          "Choose base direction",
          "Transpose Right",
          "Transpose Left"
        ],
        "colunas": [
          "Eye",
          "Unaided",
          "SPH",
          "CYL",
          "Axis",
          "Prism",
          "Base",
          "VA",
          "Reading ADD",
          "Working ADD",
          "Jaeger"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 298,
        "acoesLinha": 300,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-12",
        "titulo": "Glasses Fitting · Extended clinical documentation",
        "linha": 327,
        "ancora": "s-12",
        "campos": [
          {
            "rotulo": "Pinhole VA · OD",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 337
          },
          {
            "rotulo": "Pinhole VA · OE",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 338
          },
          {
            "rotulo": "Near VA · OD",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 339
          },
          {
            "rotulo": "Near VA · OE",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 340
          },
          {
            "rotulo": "Medições de foria",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Quatro entradas com exemplo 2 BI",
            "linha": 341
          },
          {
            "rotulo": "Método de refração",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplos JCC, duochrome, binocular balance",
            "linha": 342
          }
        ],
        "acoes": [
          "Open tests"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 331,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-13",
        "titulo": "Glasses Fitting · Fitting measurements",
        "linha": 346,
        "ancora": "s-13",
        "campos": [
          {
            "rotulo": "Right eye (OD) · PD far",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 354
          },
          {
            "rotulo": "Right eye (OD) · PD near",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 355
          },
          {
            "rotulo": "Right eye (OD) · Height",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 356
          },
          {
            "rotulo": "Left eye (OE) · PD far",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 357
          },
          {
            "rotulo": "Left eye (OE) · PD near",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 358
          },
          {
            "rotulo": "Left eye (OE) · Height",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 359
          },
          {
            "rotulo": "Total",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 360
          },
          {
            "rotulo": "Pantoscopic tilt",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "°",
            "linha": 361
          },
          {
            "rotulo": "Vertex distance (BVD)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "mm",
            "linha": 362
          },
          {
            "rotulo": "Wrap / Face-form",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "°",
            "linha": 363
          },
          {
            "rotulo": "Reading distance",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "cm",
            "linha": 364
          }
        ],
        "acoes": [],
        "colunas": [
          "Eye",
          "PD far",
          "PD near",
          "Height"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 350,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-14",
        "titulo": "Glasses Fitting · Conclusão, assinatura e retorno",
        "linha": 368,
        "ancora": "s-14",
        "campos": [
          {
            "rotulo": "Conclusions",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 380
          },
          {
            "rotulo": "Sent to ophthalmologist",
            "tipo": "controle",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 381
          },
          {
            "rotulo": "Examiner identity",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 382
          },
          {
            "rotulo": "Examiner license",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 383
          },
          {
            "rotulo": "Stored signature",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 384
          },
          {
            "rotulo": "Recommended next exam date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 385
          },
          {
            "rotulo": "Add the follow-up exam to the calendar",
            "tipo": "controle",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 386
          }
        ],
        "acoes": [
          "Save Exam",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [
          "Professional attestation",
          "Visit completion"
        ],
        "capturas": [],
        "secoesLinha": 372,
        "acoesLinha": 374,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-15",
        "titulo": "CRM · Customer Management",
        "linha": 390,
        "ancora": "s-15",
        "campos": [
          {
            "rotulo": "Search customer, phone, city…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 400
          },
          {
            "rotulo": "Segment",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 401
          }
        ],
        "acoes": [
          "Customers",
          "Segments",
          "Reminders",
          "Duplicates",
          "Details",
          "Previous",
          "Next"
        ],
        "colunas": [
          "Customer Name",
          "Phone",
          "City",
          "Segment",
          "Orders",
          "Revenue",
          "Last Order"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 394,
        "acoesLinha": 396,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-16",
        "titulo": "Service & Repairs",
        "linha": 405,
        "ancora": "s-16",
        "campos": [
          {
            "rotulo": "Search customer, item, case number",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 415
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Open / In Progress / Waiting on Customer / Waiting on Supplier / Resolved",
            "linha": 416
          }
        ],
        "acoes": [
          "New Case",
          "Quick charge — issue invoice/receipt"
        ],
        "colunas": [
          "#",
          "Customer",
          "Type",
          "Item",
          "Parts",
          "Opened",
          "Cost",
          "Status"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 409,
        "acoesLinha": 411,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-17",
        "titulo": "Service & Repairs · New Case",
        "linha": 420,
        "ancora": "s-17",
        "campos": [
          {
            "rotulo": "Search customer by name or phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 428
          },
          {
            "rotulo": "Type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Repair observado",
            "linha": 429
          },
          {
            "rotulo": "Item",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 430
          },
          {
            "rotulo": "Issue description",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 431
          },
          {
            "rotulo": "Modo de cobrança",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Direct Charge observado",
            "linha": 432
          },
          {
            "rotulo": "Charged to customer",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 433
          },
          {
            "rotulo": "Charged to customer",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 434
          }
        ],
        "acoes": [
          "Quick create customer",
          "Add item",
          "Save & Charge Now",
          "Save case",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 424,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-18",
        "titulo": "Appointment Management",
        "linha": 438,
        "ancora": "s-18",
        "campos": [
          {
            "rotulo": "Visualização",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Day / Side by side / Week / Month / Agenda",
            "linha": 446
          },
          {
            "rotulo": "Calendário",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "All calendars / My calendar / optometrista / Unassigned",
            "linha": 447
          }
        ],
        "acoes": [
          "Previous Week",
          "Next Week",
          "Connect Google Calendar",
          "New Appointment"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 442,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-19",
        "titulo": "Book New Appointment",
        "linha": 451,
        "ancora": "s-19",
        "campos": [
          {
            "rotulo": "Existing Customer / Walk-in Customer / New Customer",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 459
          },
          {
            "rotulo": "Search existing customer",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 460
          },
          {
            "rotulo": "Date",
            "tipo": "data",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 461
          },
          {
            "rotulo": "Time",
            "tipo": "hora",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 462
          },
          {
            "rotulo": "Duration",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "30 minutes inicial",
            "linha": 463
          },
          {
            "rotulo": "Appointment Type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Eye Exam inicial",
            "linha": 464
          },
          {
            "rotulo": "Optometrist",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 465
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 466
          }
        ],
        "acoes": [
          "Book Appointment",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 455,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-20",
        "titulo": "Customers Due for an Exam",
        "linha": 470,
        "ancora": "s-20",
        "campos": [
          {
            "rotulo": "Intervalo",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "12 months inicial",
            "linha": 480
          },
          {
            "rotulo": "Search by name or phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 481
          }
        ],
        "acoes": [
          "Customer Recall",
          "Manage Reminders",
          "Schedule Settings",
          "Call",
          "WhatsApp"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 474,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-21",
        "titulo": "Sticky Board",
        "linha": 485,
        "ancora": "s-21",
        "campos": [
          {
            "rotulo": "Write your note here…",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 495
          },
          {
            "rotulo": "Data de lembrete",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 496
          },
          {
            "rotulo": "Cor",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Yellow / pink / blue / green / orange / purple",
            "linha": 497
          }
        ],
        "acoes": [
          "New Note",
          "Delete"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 489,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-22",
        "titulo": "Sales & Orders Center",
        "linha": 501,
        "ancora": "s-22",
        "campos": [
          {
            "rotulo": "Search by customer, number, phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 511
          },
          {
            "rotulo": "Status de pedido",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Open / Draft / Confirmed / Sent / In Production / Arrived / Ready / Delivered",
            "linha": 512
          }
        ],
        "acoes": [
          "New Eyeglasses Order",
          "Contact Lens Sale",
          "New Product Sale",
          "Abrir pedido"
        ],
        "colunas": [
          "#",
          "Customer",
          "Date",
          "Items",
          "Total",
          "Status",
          "Payment"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 505,
        "acoesLinha": 507,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-23",
        "titulo": "New Sales Order · Eyeglasses",
        "linha": 516,
        "ancora": "s-23",
        "campos": [
          {
            "rotulo": "Customer",
            "tipo": "busca",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Nome ou telefone",
            "linha": 528
          },
          {
            "rotulo": "Frame",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Item de estoque",
            "linha": 529
          },
          {
            "rotulo": "Supplied by",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 530
          },
          {
            "rotulo": "Manufacturer",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 531
          },
          {
            "rotulo": "Model",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 532
          },
          {
            "rotulo": "Color",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 533
          },
          {
            "rotulo": "Bridge",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 534
          },
          {
            "rotulo": "Width",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 535
          },
          {
            "rotulo": "Temple length",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 536
          },
          {
            "rotulo": "Height da armação",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 537
          },
          {
            "rotulo": "Lens type",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Single / Bifocal / Multifocal / Office / Reading",
            "linha": 538
          },
          {
            "rotulo": "Index / thickness",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "1.5 / 1.6 / 1.67 / 1.74 / 1.8 / 1.9",
            "linha": 539
          },
          {
            "rotulo": "Tratamentos",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Antirreflexo / HMC / bloqueio azul / fotocromático / endurecido / UV / repelente a óleo/água / espelhado",
            "linha": 540
          },
          {
            "rotulo": "Fornecedor de lentes",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 541
          },
          {
            "rotulo": "Group",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 542
          },
          {
            "rotulo": "Right model",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 543
          },
          {
            "rotulo": "Left model",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 544
          },
          {
            "rotulo": "Color da lente",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 545
          },
          {
            "rotulo": "Coating",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 546
          },
          {
            "rotulo": "Base material",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 547
          },
          {
            "rotulo": "Segment",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 548
          },
          {
            "rotulo": "Height da lente",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 549
          },
          {
            "rotulo": "Subtotal",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 550
          },
          {
            "rotulo": "Order-wide discount",
            "tipo": "seleção e decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 551
          },
          {
            "rotulo": "Total",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 552
          },
          {
            "rotulo": "Promised date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 553
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 554
          },
          {
            "rotulo": "Scan or type barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Código de barras",
            "linha": 555
          }
        ],
        "acoes": [
          "Save Draft",
          "Confirm Order",
          "Imprimir",
          "Quick create customer",
          "Select a frame",
          "Adicionar linha"
        ],
        "colunas": [],
        "secoes": [
          "Frame",
          "Lenses",
          "Order Items"
        ],
        "capturas": [],
        "secoesLinha": 520,
        "acoesLinha": 522,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-24",
        "titulo": "Edit Sales Order · Pedido existente",
        "linha": 559,
        "ancora": "s-24",
        "campos": [
          {
            "rotulo": "Frame",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 569
          },
          {
            "rotulo": "Lens type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 570
          },
          {
            "rotulo": "Order-wide discount",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 571
          },
          {
            "rotulo": "Order discount",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 572
          },
          {
            "rotulo": "Internal notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 573
          },
          {
            "rotulo": "Scan or type barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 574
          },
          {
            "rotulo": "Desconto por item",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 575
          }
        ],
        "acoes": [
          "Abrir pedido",
          "Editar campos"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 563,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-25",
        "titulo": "Inventory Management",
        "linha": 579,
        "ancora": "s-25",
        "campos": [
          {
            "rotulo": "Search product…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 589
          },
          {
            "rotulo": "Scan or type barcode…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 590
          },
          {
            "rotulo": "Category",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 591
          }
        ],
        "acoes": [
          "Butterfly Tag Printing",
          "Receive stock",
          "Quick sale",
          "New product",
          "History",
          "Update stock",
          "Edit"
        ],
        "colunas": [
          "Product name",
          "Category",
          "Supplier",
          "Stock",
          "Cost price",
          "Price",
          "Warranty"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 583,
        "acoesLinha": 585,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-26",
        "titulo": "Inventory · New product",
        "linha": 595,
        "ancora": "s-26",
        "campos": [
          {
            "rotulo": "Category",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Frames observado",
            "linha": 603
          },
          {
            "rotulo": "Product name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 604
          },
          {
            "rotulo": "SKU",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Escaneável",
            "linha": 605
          },
          {
            "rotulo": "Supplier",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 606
          },
          {
            "rotulo": "Cost price",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 607
          },
          {
            "rotulo": "Sell price",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 608
          },
          {
            "rotulo": "Stock quantity",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 609
          },
          {
            "rotulo": "Minimum stock threshold",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 610
          },
          {
            "rotulo": "Maximum stock threshold",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 611
          },
          {
            "rotulo": "Warranty period (months)",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 612
          },
          {
            "rotulo": "Supplied by",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 613
          },
          {
            "rotulo": "Manufacturer",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 614
          },
          {
            "rotulo": "Model",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 615
          },
          {
            "rotulo": "Color",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 616
          },
          {
            "rotulo": "Bridge",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 617
          },
          {
            "rotulo": "Width",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 618
          },
          {
            "rotulo": "Temple length",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 619
          },
          {
            "rotulo": "Height",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 620
          },
          {
            "rotulo": "Description / notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 621
          }
        ],
        "acoes": [
          "Add supplier",
          "Select supplier",
          "Save product",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 599,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-27",
        "titulo": "Inventory · Receive Stock from Supplier",
        "linha": 625,
        "ancora": "s-27",
        "campos": [
          {
            "rotulo": "Supplier",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Mostrado como opcional",
            "linha": 635
          },
          {
            "rotulo": "Product",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 636
          },
          {
            "rotulo": "Qty",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 637
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Referência da entrega e observações",
            "linha": 638
          }
        ],
        "acoes": [
          "Add Row",
          "Receive Stock",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 629,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-28",
        "titulo": "Inventory · Butterfly Tag Printing",
        "linha": 642,
        "ancora": "s-28",
        "campos": [
          {
            "rotulo": "Width (mm)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 650
          },
          {
            "rotulo": "Height (mm)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 651
          },
          {
            "rotulo": "Quantidade de etiquetas por produto",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 652
          }
        ],
        "acoes": [
          "Print",
          "Cancel",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 646,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-29",
        "titulo": "Inventory · Quick Sale + Generate Document",
        "linha": 656,
        "ancora": "s-29",
        "campos": [
          {
            "rotulo": "Customer",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 666
          },
          {
            "rotulo": "Produto",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome, SKU ou categoria",
            "linha": 667
          },
          {
            "rotulo": "Qty",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 668
          },
          {
            "rotulo": "Price",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 669
          },
          {
            "rotulo": "Generate Document",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 670
          },
          {
            "rotulo": "Produto grátis / brinde",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 671
          },
          {
            "rotulo": "Document type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 672
          },
          {
            "rotulo": "Payment method",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 673
          }
        ],
        "acoes": [
          "Add Row",
          "Complete Sale + Generate Document",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 660,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-30",
        "titulo": "Suppliers & Price Lists",
        "linha": 677,
        "ancora": "s-30",
        "campos": [
          {
            "rotulo": "Search supplier, contact, phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 687
          },
          {
            "rotulo": "Category",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "All / Lenses / Contact Lenses / Frames / General",
            "linha": 688
          }
        ],
        "acoes": [
          "New Supplier",
          "Edit Supplier",
          "Import price list",
          "Previous",
          "Next"
        ],
        "colunas": [
          "Supplier Name",
          "Contact Person",
          "Phone",
          "Email",
          "Category"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 681,
        "acoesLinha": 683,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-31",
        "titulo": "Suppliers · Add New Supplier",
        "linha": 692,
        "ancora": "s-31",
        "campos": [
          {
            "rotulo": "Supplier Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 700
          },
          {
            "rotulo": "Contact Person",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 701
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 702
          },
          {
            "rotulo": "Order Email",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 703
          }
        ],
        "acoes": [
          "Save",
          "Cancel",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 696,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-32",
        "titulo": "Accounting",
        "linha": 707,
        "ancora": "s-32",
        "campos": [
          {
            "rotulo": "This Month",
            "tipo": "filtro de período",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 715
          },
          {
            "rotulo": "All Document Types",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 716
          },
          {
            "rotulo": "Search by customer, document number",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 717
          }
        ],
        "acoes": [
          "New Document",
          "Record Payment",
          "Export CSV",
          "Documents",
          "Monthly Chart",
          "By Type"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 711,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-33",
        "titulo": "Accounting · Generate Document",
        "linha": 721,
        "ancora": "s-33",
        "campos": [
          {
            "rotulo": "Search customer by name or phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 731
          },
          {
            "rotulo": "Customer email (to send the invoice)",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 732
          },
          {
            "rotulo": "Document type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Tax Invoice/Receipt observado",
            "linha": 733
          },
          {
            "rotulo": "Método de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / cartão físico / Bank Transfer / Check / Bit / PayBox",
            "linha": 734
          },
          {
            "rotulo": "Scan or type barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Código de barras",
            "linha": 735
          },
          {
            "rotulo": "Description",
            "tipo": "busca ou texto livre",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 736
          },
          {
            "rotulo": "Qty",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 737
          },
          {
            "rotulo": "Price",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 738
          }
        ],
        "acoes": [
          "Quick create customer",
          "Add row",
          "Create payment link",
          "Generate document",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 725,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-34",
        "titulo": "Accounting · Record Payment",
        "linha": 742,
        "ancora": "s-34",
        "campos": [
          {
            "rotulo": "Amount",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 750
          },
          {
            "rotulo": "Payment method",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Credit Card observado",
            "linha": 751
          },
          {
            "rotulo": "Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 752
          },
          {
            "rotulo": "Reference / transaction number",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Opcional indicado",
            "linha": 753
          },
          {
            "rotulo": "Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 754
          }
        ],
        "acoes": [
          "Save Payment",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 746,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-35",
        "titulo": "Expenses",
        "linha": 758,
        "ancora": "s-35",
        "campos": [
          {
            "rotulo": "This month",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 766
          },
          {
            "rotulo": "All categories",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 767
          },
          {
            "rotulo": "Search supplier, description, reference",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 768
          }
        ],
        "acoes": [
          "New Expense"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 762,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-36",
        "titulo": "Expenses · New Expense",
        "linha": 772,
        "ancora": "s-36",
        "campos": [
          {
            "rotulo": "Supplier",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 780
          },
          {
            "rotulo": "Supplier (description)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 781
          },
          {
            "rotulo": "Category",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 782
          },
          {
            "rotulo": "Expense date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 783
          },
          {
            "rotulo": "Total (incl. VAT)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 784
          },
          {
            "rotulo": "VAT",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "0% / 17% / 18%",
            "linha": 785
          },
          {
            "rotulo": "Payment method",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Bank transfer observado",
            "linha": 786
          },
          {
            "rotulo": "Reference / supplier doc no.",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 787
          },
          {
            "rotulo": "Description",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 788
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 789
          }
        ],
        "acoes": [
          "New Supplier",
          "Save expense",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 776,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-37",
        "titulo": "Reports & Analytics",
        "linha": 793,
        "ancora": "s-37",
        "campos": [
          {
            "rotulo": "Janela",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "6 months observado",
            "linha": 805
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 806
          },
          {
            "rotulo": "Idade",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 807
          }
        ],
        "acoes": [
          "Sales intelligence",
          "Revenue Stats",
          "General",
          "Profitability",
          "Supplier+Stock",
          "Inventory",
          "Forecast",
          "Dead Stock",
          "Movements",
          "Transactions",
          "Orders",
          "Open Balances",
          "Exam Conversion",
          "Sales Breakdown",
          "Discount Analysis",
          "Export customers"
        ],
        "colunas": [
          "Customer",
          "Suggested offer",
          "Total spend",
          "Supplier",
          "Product",
          "Category",
          "Units",
          "Sales",
          "Segment",
          "Customers",
          "Top product",
          "Age/Gender",
          "Preference",
          "Amount",
          "Age group"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 797,
        "acoesLinha": 799,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-38",
        "titulo": "Attendance Clock",
        "linha": 811,
        "ancora": "s-38",
        "campos": [
          {
            "rotulo": "Staff member",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 821
          },
          {
            "rotulo": "Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "Opcional indicado",
            "linha": 822
          },
          {
            "rotulo": "From",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 823
          },
          {
            "rotulo": "To",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 824
          },
          {
            "rotulo": "Staff filter",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 825
          }
        ],
        "acoes": [
          "Start shift",
          "End shift",
          "Current month",
          "Export to Excel"
        ],
        "colunas": [
          "Staff member",
          "Total hours",
          "Active days",
          "Shifts",
          "Open shifts"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 815,
        "acoesLinha": 817,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-39",
        "titulo": "Settings · General",
        "linha": 829,
        "ancora": "s-39",
        "campos": [
          {
            "rotulo": "Business Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 839
          },
          {
            "rotulo": "Address",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 840
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 841
          },
          {
            "rotulo": "Email",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 842
          },
          {
            "rotulo": "Website",
            "tipo": "URL",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 843
          },
          {
            "rotulo": "License no.",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 844
          },
          {
            "rotulo": "Next exam number",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 845
          },
          {
            "rotulo": "Currency",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 846
          },
          {
            "rotulo": "Logo",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 847
          },
          {
            "rotulo": "Tema",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 848
          },
          {
            "rotulo": "Glasses Fitting",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 849
          },
          {
            "rotulo": "Contact Lens Fitting",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 850
          },
          {
            "rotulo": "Binocular Tests",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 851
          },
          {
            "rotulo": "Eye Health",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 852
          },
          {
            "rotulo": "Driving License Exam",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 853
          },
          {
            "rotulo": "Objective refraction",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 854
          },
          {
            "rotulo": "Reason for visit",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 855
          },
          {
            "rotulo": "Extended clinical documentation",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 856
          },
          {
            "rotulo": "Fitting measurements",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 857
          },
          {
            "rotulo": "Modelos para fornecedores",
            "tipo": "switches",
            "obrigatorio": "Não indicada",
            "formato": "Shamir / Wetzlich / OptoVision / Optimez",
            "linha": 858
          },
          {
            "rotulo": "Call",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 859
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 860
          },
          {
            "rotulo": "Email",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 861
          },
          {
            "rotulo": "Sale",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 862
          },
          {
            "rotulo": "Campos habilitados da ficha",
            "tipo": "switches",
            "obrigatorio": "Não indicada",
            "formato": "ID Number, File No., Sex, Profession, Home/Other/Work Phone, Email, City, Street, Neighborhood, Zip Code, Workplace, Health Fund, Dominant Eye, Next Exam Date, VIP Customer, SMS Consent, General Notes",
            "linha": 863
          }
        ],
        "acoes": [
          "General",
          "Integrations",
          "Backup & Data",
          "Danger Zone",
          "Add / Remove Modules",
          "Cancel Subscription & Standing Order",
          "Choose file",
          "Save Settings"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 833,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-40",
        "titulo": "Contact Us",
        "linha": 867,
        "ancora": "s-40",
        "campos": [
          {
            "rotulo": "Full name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 875
          },
          {
            "rotulo": "Country code",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 876
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 877
          },
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 878
          },
          {
            "rotulo": "Subject",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 879
          },
          {
            "rotulo": "Message",
            "tipo": "texto longo",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 880
          },
          {
            "rotulo": "Anexo",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "Até 10 MB",
            "linha": 881
          }
        ],
        "acoes": [
          "Remote assistance",
          "Send message",
          "About"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 871,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-41",
        "titulo": "Contact Lens Fitting",
        "linha": 885,
        "ancora": "s-41",
        "campos": [
          {
            "rotulo": "Exam Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 897
          },
          {
            "rotulo": "Optometrist Name",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 898
          },
          {
            "rotulo": "Prescription valid until",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 899
          },
          {
            "rotulo": "Clinical Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 900
          },
          {
            "rotulo": "Pre-Exam Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 901
          },
          {
            "rotulo": "Reason for Visit",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 902
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 903
          },
          {
            "rotulo": "Conclusions",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 904
          },
          {
            "rotulo": "Recommended next exam date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 905
          },
          {
            "rotulo": "Lens type",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 906
          },
          {
            "rotulo": "Replacement schedule",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 907
          },
          {
            "rotulo": "Material",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo Silicone hydrogel",
            "linha": 908
          },
          {
            "rotulo": "Brand / model",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 909
          },
          {
            "rotulo": "OD · VA",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 910
          },
          {
            "rotulo": "OD · SPH",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 911
          },
          {
            "rotulo": "OD · CYL",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 912
          },
          {
            "rotulo": "OD · Axis",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 913
          },
          {
            "rotulo": "OD · Base curve (BC)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 914
          },
          {
            "rotulo": "OD · Diameter (DIA)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 915
          },
          {
            "rotulo": "OD · ADD",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 916
          },
          {
            "rotulo": "OD · K",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 917
          },
          {
            "rotulo": "OE · VA",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 918
          },
          {
            "rotulo": "OE · SPH",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 919
          },
          {
            "rotulo": "OE · CYL",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 920
          },
          {
            "rotulo": "OE · Axis",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 921
          },
          {
            "rotulo": "OE · Base curve (BC)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 922
          },
          {
            "rotulo": "OE · Diameter (DIA)",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 923
          },
          {
            "rotulo": "OE · ADD",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 924
          },
          {
            "rotulo": "OE · K",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 925
          },
          {
            "rotulo": "Recommended solution",
            "tipo": "seletor",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 926
          },
          {
            "rotulo": "Daily wear hours",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 927
          },
          {
            "rotulo": "Fitting notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 928
          }
        ],
        "acoes": [
          "Copiar OD → OE",
          "Copiar OE → OD",
          "Copy from previous exam",
          "Copy from spectacle Rx (vertex-corrected)",
          "Search brand or model",
          "Save Exam",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [
          "Smart lens recommendations",
          "Optional additional tests",
          "Wear and care instructions",
          "Professional attestation",
          "Visit completion"
        ],
        "capturas": [],
        "secoesLinha": 889,
        "acoesLinha": 891,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-42",
        "titulo": "Binocular Tests",
        "linha": 932,
        "ancora": "s-42",
        "campos": [
          {
            "rotulo": "Exam Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 944
          },
          {
            "rotulo": "Optometrist Name",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 945
          },
          {
            "rotulo": "Prescription valid until",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 946
          },
          {
            "rotulo": "Clinical Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 947
          },
          {
            "rotulo": "Pre-Exam Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 948
          },
          {
            "rotulo": "Reason for Visit",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 949
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 950
          },
          {
            "rotulo": "Conclusions",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 951
          },
          {
            "rotulo": "Recommended next exam date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 952
          },
          {
            "rotulo": "Versions / Ductions",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 953
          },
          {
            "rotulo": "NPC – break / recovery (cm)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 5/8",
            "linha": 954
          },
          {
            "rotulo": "AC/A ratio",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 955
          },
          {
            "rotulo": "NPA Right",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 956
          },
          {
            "rotulo": "NPA Left",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 957
          },
          {
            "rotulo": "NPA Binocular",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 958
          },
          {
            "rotulo": "Phoria test method",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 959
          },
          {
            "rotulo": "Horizontal phoria · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 960
          },
          {
            "rotulo": "Horizontal phoria · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 961
          },
          {
            "rotulo": "Vertical phoria · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 962
          },
          {
            "rotulo": "Vertical phoria · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 963
          },
          {
            "rotulo": "Stereo test method",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 964
          },
          {
            "rotulo": "Stereo acuity",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 965
          },
          {
            "rotulo": "Worth 4 Dot",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 966
          },
          {
            "rotulo": "Bagolini",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 967
          },
          {
            "rotulo": "Fixation disparity",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 968
          },
          {
            "rotulo": "Suppression",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 969
          },
          {
            "rotulo": "BI (converge) · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 970
          },
          {
            "rotulo": "BO (diverge) · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 971
          },
          {
            "rotulo": "Supra vergence · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 972
          },
          {
            "rotulo": "Infra vergence · Distance",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 973
          },
          {
            "rotulo": "BI (converge) · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 974
          },
          {
            "rotulo": "BO (diverge) · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 975
          },
          {
            "rotulo": "Supra vergence · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 976
          },
          {
            "rotulo": "Infra vergence · Near",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Trinca Blur / Break / Recovery",
            "linha": 977
          },
          {
            "rotulo": "Amplitude (D)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 978
          },
          {
            "rotulo": "Facility (cpm)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 979
          },
          {
            "rotulo": "MEM / lag (D)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 980
          },
          {
            "rotulo": "NRA (D)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 981
          },
          {
            "rotulo": "PRA (D)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 982
          },
          {
            "rotulo": "Diagnosis / interpretation",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 983
          },
          {
            "rotulo": "Recommendations, prism or vision therapy",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 984
          }
        ],
        "acoes": [
          "Copy from previous exam",
          "Save Exam",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [
          "3D pupil alignment",
          "Motility & alignment",
          "Cover Test",
          "Phoria",
          "Sensory tests",
          "Vergence ranges",
          "Accommodation",
          "Live clinical summary"
        ],
        "capturas": [],
        "secoesLinha": 936,
        "acoesLinha": 938,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-43",
        "titulo": "Eye Health",
        "linha": 988,
        "ancora": "s-43",
        "campos": [
          {
            "rotulo": "Exam Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1000
          },
          {
            "rotulo": "Optometrist Name",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1001
          },
          {
            "rotulo": "Prescription valid until",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1002
          },
          {
            "rotulo": "Clinical Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1003
          },
          {
            "rotulo": "Pre-Exam Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1004
          },
          {
            "rotulo": "Reason for Visit",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1005
          },
          {
            "rotulo": "Dominant Eye",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1006
          },
          {
            "rotulo": "Conclusions",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1007
          },
          {
            "rotulo": "Recommended next exam date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1008
          },
          {
            "rotulo": "IOP · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1009
          },
          {
            "rotulo": "Pachymetry (µm) · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1010
          },
          {
            "rotulo": "Tear Break-Up Time (sec) · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1011
          },
          {
            "rotulo": "Schirmer test (mm) · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1012
          },
          {
            "rotulo": "Pupil size in light (mm) · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1013
          },
          {
            "rotulo": "Pupil size in dark (mm) · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1014
          },
          {
            "rotulo": "C/D ratio · Right",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1015
          },
          {
            "rotulo": "Amsler grid · Right",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1016
          },
          {
            "rotulo": "IOP · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1017
          },
          {
            "rotulo": "Pachymetry (µm) · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1018
          },
          {
            "rotulo": "Tear Break-Up Time (sec) · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1019
          },
          {
            "rotulo": "Schirmer test (mm) · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1020
          },
          {
            "rotulo": "Pupil size in light (mm) · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1021
          },
          {
            "rotulo": "Pupil size in dark (mm) · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1022
          },
          {
            "rotulo": "C/D ratio · Left",
            "tipo": "texto numérico",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1023
          },
          {
            "rotulo": "Amsler grid · Left",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1024
          },
          {
            "rotulo": "Motility (EOM)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1025
          },
          {
            "rotulo": "Confrontation fields",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1026
          },
          {
            "rotulo": "Subjective / chief complaint",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1027
          },
          {
            "rotulo": "Objective findings",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1028
          },
          {
            "rotulo": "Lids / lashes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1029
          },
          {
            "rotulo": "Conjunctiva / sclera",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1030
          },
          {
            "rotulo": "Cornea",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1031
          },
          {
            "rotulo": "Anterior chamber",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1032
          },
          {
            "rotulo": "Iris",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1033
          },
          {
            "rotulo": "Lens",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1034
          },
          {
            "rotulo": "Tears / fluorescein",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1035
          },
          {
            "rotulo": "Vitreous",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1036
          },
          {
            "rotulo": "Disc / C/D",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1037
          },
          {
            "rotulo": "Macula",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1038
          },
          {
            "rotulo": "Vessels",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1039
          },
          {
            "rotulo": "Periphery",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1040
          },
          {
            "rotulo": "Notes",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1041
          }
        ],
        "acoes": [
          "Copy from previous exam",
          "Save Exam",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [
          "Visual Acuity",
          "Refraction",
          "Vision Function & Focus",
          "Intraocular Pressure",
          "Eye Health Scan",
          "Live clinical summary"
        ],
        "capturas": [],
        "secoesLinha": 992,
        "acoesLinha": 994,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-44",
        "titulo": "Contact Lens Sale",
        "linha": 1045,
        "ancora": "s-44",
        "campos": [
          {
            "rotulo": "Customer",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome ou telefone",
            "linha": 1055
          },
          {
            "rotulo": "Scan or type barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1056
          },
          {
            "rotulo": "Order-wide discount",
            "tipo": "seleção e decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1057
          },
          {
            "rotulo": "Data de entrega / retirada",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1058
          },
          {
            "rotulo": "Observações internas",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1059
          },
          {
            "rotulo": "Free Item",
            "tipo": "controle",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1060
          },
          {
            "rotulo": "Search product by name, SKU or category",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1061
          }
        ],
        "acoes": [
          "Save Draft",
          "Confirm Order",
          "Imprimir",
          "Quick create customer"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1049,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-45",
        "titulo": "Staff & Permissions",
        "linha": 1065,
        "ancora": "s-45",
        "campos": [
          {
            "rotulo": "Search staff…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1075
          }
        ],
        "acoes": [
          "Staff Members",
          "Roles & Permissions",
          "Attendance",
          "Action History",
          "New Staff",
          "Edit details",
          "Attendance Portal",
          "Share portal",
          "Reset password",
          "Delete user"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1069,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-46",
        "titulo": "Staff · Add New Staff Member",
        "linha": 1079,
        "ancora": "s-46",
        "campos": [
          {
            "rotulo": "First Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 1089
          },
          {
            "rotulo": "Last Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1090
          },
          {
            "rotulo": "Role",
            "tipo": "combobox",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Sales observado",
            "linha": 1091
          },
          {
            "rotulo": "Custom Role",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Opcional indicado",
            "linha": 1092
          },
          {
            "rotulo": "Professional license number",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1093
          },
          {
            "rotulo": "Access Code",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Opcional indicado",
            "linha": 1094
          },
          {
            "rotulo": "Password (for system login)",
            "tipo": "senha",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 1095
          },
          {
            "rotulo": "Cor de calendário/identificação",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cinza, vermelho, laranja, amarelo, verde, teal, azul, índigo, roxo, rosa",
            "linha": 1096
          },
          {
            "rotulo": "Assinatura profissional",
            "tipo": "desenho ou arquivo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1097
          }
        ],
        "acoes": [
          "Draw",
          "Upload Image",
          "Clear",
          "Save Signature",
          "Create Staff",
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1083,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-47",
        "titulo": "Settings · Integrations",
        "linha": 1101,
        "ancora": "s-47",
        "campos": [
          {
            "rotulo": "Accounting provider",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1111
          },
          {
            "rotulo": "Payment provider",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1112
          },
          {
            "rotulo": "Terminal provider",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1113
          }
        ],
        "acoes": [
          "Save Settings"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1105,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-48",
        "titulo": "Settings · Backup & Data",
        "linha": 1117,
        "ancora": "s-48",
        "campos": [
          {
            "rotulo": "How often to remind?",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Once a week observado",
            "linha": 1129
          },
          {
            "rotulo": "Daily automatic backup time",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "02:00 observado",
            "linha": 1130
          },
          {
            "rotulo": "Choose backup file",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "JSON",
            "linha": 1131
          }
        ],
        "acoes": [
          "Download Customers, Exams & Documents",
          "Download JSON Backup",
          "Connect my Google Drive",
          "Connect Google Calendar",
          "Run cloud backup",
          "Import Data",
          "Save Settings"
        ],
        "colunas": [],
        "secoes": [
          "Customer File Export Reminder",
          "Full Backup (JSON)",
          "Cloud Backup (Google Drive)",
          "Restore from JSON File",
          "Import from Excel"
        ],
        "capturas": [],
        "secoesLinha": 1121,
        "acoesLinha": 1123,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-49",
        "titulo": "Settings · Danger Zone",
        "linha": 1135,
        "ancora": "s-49",
        "campos": [],
        "acoes": [
          "Cancel subscription",
          "Delete account"
        ],
        "colunas": [],
        "secoes": [
          "Cancel payment and standing order",
          "Permanently delete account"
        ],
        "capturas": [],
        "secoesLinha": 1139,
        "acoesLinha": 1141,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-50",
        "titulo": "Inventory · Confirmação de recebimento",
        "linha": 1147,
        "ancora": "s-50",
        "campos": [
          {
            "rotulo": "Quantidade recebida",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "2 no cenário fictício",
            "linha": 1157
          }
        ],
        "acoes": [
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1151,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-51",
        "titulo": "Inventory · Stock History",
        "linha": 1161,
        "ancora": "s-51",
        "campos": [],
        "acoes": [
          "Close"
        ],
        "colunas": [
          "Date",
          "Type",
          "Quantity",
          "Reason / note",
          "Performed by"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 1165,
        "acoesLinha": 1167,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-52",
        "titulo": "Product Sale",
        "linha": 1173,
        "ancora": "s-52",
        "campos": [
          {
            "rotulo": "Customer",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome ou telefone",
            "linha": 1183
          },
          {
            "rotulo": "Scan or type barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1184
          },
          {
            "rotulo": "Search product by name, SKU or category",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1185
          },
          {
            "rotulo": "Free Item",
            "tipo": "controle",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1186
          },
          {
            "rotulo": "Order-wide discount",
            "tipo": "seleção e decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1187
          },
          {
            "rotulo": "Data de entrega / retirada",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1188
          },
          {
            "rotulo": "Observações internas",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1189
          }
        ],
        "acoes": [
          "Save Draft",
          "Confirm Order",
          "Imprimir",
          "Quick create customer"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1177,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Exames especializados",
        "linha": 1195,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lentes de contato, binoculares, saúde ocular e exame de habilitação são exibidos conforme configuração. O inventário inclui exame de óculos, lentes de contato, visão binocular e saúde ocular. A habilitação aparece na configuração, sem formulário aberto.",
          "[Roteiro](https://be-focus.net/DemoTour)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Lentes de contato e venda geral",
        "linha": 1196,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "O centro exibe links separados para a venda de lente de contato e a venda geral. Ambos os formulários foram abertos e estão no inventário. As variações por item são condicionais à seleção no carrinho.",
          "Sales & Orders Center"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Subabas do cliente",
        "linha": 1197,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Orders & Purchases, Service & Repairs, Clinical Notes, Old Glasses, Referrals e Reminders ficaram identificadas na navegação da ficha. Abertura inicial de Documents registrada.",
          "Ficha do cliente e [roteiro](https://be-focus.net/DemoTour)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "CRM avançado e retorno",
        "linha": 1198,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Segmentos, duplicatas e lembretes aparecem no CRM. O roteiro descreve filtros VIP, aniversários, inatividade, log de chamadas, WhatsApp e e-mail.",
          "[Roteiro](https://be-focus.net/DemoTour)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Fornecedor e envio de lentes",
        "linha": 1199,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastro, listas e importação de preços vinculados ao fornecedor. O roteiro anuncia formulários por laboratório/fornecedor e rastreio de pedidos.",
          "[Roteiro](https://be-focus.net/DemoTour)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-06",
        "titulo": "Equipe e permissões",
        "linha": 1200,
        "ancora": "d-06",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Staff, inclusão de funcionário e Attendance Clock foram abertos. Perfis de optometrista, vendedor e gerente e permissões personalizadas são descritos no roteiro.",
          "[Roteiro](https://be-focus.net/DemoTour)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-07",
        "titulo": "Integrações, backup e caixa",
        "linha": 1201,
        "ancora": "d-07",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Xero, agenda, Stripe/Square/Adyen/Worldline/myPOS, terminal, pagamento por link e backups são divulgados pelo fornecedor. Ajustes de integração e credenciais ficaram pendentes.",
          "[Produto e planos](https://be-focus.net/)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "Os estados foram inspecionados com dados fictícios. A validação de persistência, envio, pagamento, backup e integração em produção fica fora da demonstração.",
        "linha": 1217
      },
      {
        "texto": "Documents e Orders & Purchases apresentaram o mesmo erro temporário na ficha de exemplo. Reload recuperou a navegação. As demais subabas dependem de prosseguir a partir de um estado que carregue de forma estável. O exame de habilitação, subabas clínicas restantes, ações secundárias de Staff, parâmetros de relatórios e documentos finais precisam de complementação.",
        "linha": 1218
      },
      {
        "texto": "A demonstração usa configurações e moedas de referência estrangeiras. Os documentos fiscais do produto são mapeados como tais, sem equivalência presumida com NFC-e ou NFS-e brasileiras.",
        "linha": 1219
      },
      {
        "texto": "Os endereços internos podem exigir entrar pela demonstração antes de abrir a tela. Use o menu indicado para reproduzir o estado.",
        "linha": 1220
      }
    ],
    "complementos": [
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 1203
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Cliente → visita → refração → receita assinada → retorno.** A ficha abre com cliente selecionado. As configurações habilitam tipos e blocos de exame. O formulário combina motivo, histórico, refração objetiva, prescrição subjetiva OD/OE, medidas de montagem, conclusão e retorno. A identidade/licença/assinatura do profissional é uma dependência da conclusão. A interface oferece agendar o exame de retorno na conclusão.",
        "linha": 1205
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Ficha/exame → pedido de óculos → fornecedor → retirada.** O centro diferencia pedido de óculos, venda de contato e venda geral. No pedido de óculos o cliente ancora o registro, com seleção de armação, parâmetros técnicos da lente e fornecedor. Previsão, status e pagamento aparecem no centro. A baixa de estoque após venda e o aviso de retirada são descritos no roteiro. No teste fictício de entrada, o diálogo confirmou duas unidades, mas a lista e o histórico continuaram com os dados anteriores. O efeito em saldo permaneceu sem validação.",
        "linha": 1207
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Estoque → venda → cobrança → documento.** Recebimento depende de linhas de produto, quantidade e opcionalmente fornecedor. Venda rápida combina SKU, quantidade, preços, brinde, método e geração de documento. Emissão avulsa inclui cliente, e-mail, linhas e método, com dependência de terminal para cartão. Alterações externas são simuladas na demo.",
        "linha": 1209
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Pós-venda → peças → cobrança.** Um caso de reparo seleciona cliente, item, problema e tipo. ‘Add item’ amplia o escopo para peças. ‘Save & Charge Now’ vincula o atendimento à cobrança em um passo. Status de espera por cliente e fornecedor aparecem na lista.",
        "linha": 1211
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Agenda → profissional → lembretes.** Agendamento diferencia cliente existente, avulso e novo. Data e hora são obrigatórias na interface. A visão de agenda filtra profissional, e o módulo de retorno filtra prazo e permite ações de contato. A sincronização depende de integração Google Calendar.",
        "linha": 1213
      }
    ]
  },
  {
    "id": "brnamgy",
    "nome": "Brnamgy Optical Stores",
    "fonte": "Sistemas/Analises/oticas/brnamgy/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Apresentação do módulo Optical stores",
        "linha": 95,
        "ancora": "p-01",
        "campos": [],
        "acoes": [
          "Start your free trial",
          "Try the demo",
          "Pricing"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 99,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Entrada automática da demonstração",
        "linha": 105,
        "ancora": "p-02",
        "campos": [],
        "acoes": [
          "Continuar automaticamente",
          "Alternar idioma"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 109,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Home · Painel da ótica",
        "linha": 115,
        "ancora": "s-01",
        "campos": [
          {
            "rotulo": "Filial",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "All branches ou uma filial",
            "linha": 127
          },
          {
            "rotulo": "Busca global",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Cliente, telefone ou número de recibo",
            "linha": 128
          }
        ],
        "acoes": [
          "Customer check-in",
          "Pickups",
          "Daily report",
          "Stock",
          "Expenses",
          "Receipts",
          "Attendance",
          "Notifications",
          "Refresh data"
        ],
        "colunas": [],
        "secoes": [
          "Visão por filial",
          "Vendas",
          "Equipe",
          "Lab & pickups"
        ],
        "capturas": [],
        "secoesLinha": 119,
        "acoesLinha": 121,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "Customer check-in · Seleção da filial",
        "linha": 132,
        "ancora": "s-02",
        "campos": [
          {
            "rotulo": "Filial",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Uma das três lojas fictícias",
            "linha": 144
          }
        ],
        "acoes": [
          "Selecionar filial"
        ],
        "colunas": [],
        "secoes": [
          "Front desk"
        ],
        "capturas": [],
        "secoesLinha": 136,
        "acoesLinha": 138,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Customer check-in · Cliente e receita",
        "linha": 148,
        "ancora": "s-03",
        "campos": [
          {
            "rotulo": "Customer phone number",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Pesquisa por telefone do cliente",
            "linha": 162
          },
          {
            "rotulo": "Última visita",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 163
          },
          {
            "rotulo": "Nº de recibos",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 164
          }
        ],
        "acoes": [
          "Search",
          "Another customer",
          "Edit",
          "New",
          "Pickups"
        ],
        "colunas": [
          "Distância",
          "Leitura",
          "IPD",
          "SPH",
          "CYL",
          "AXIS"
        ],
        "secoes": [
          "Customer & prescription"
        ],
        "capturas": [],
        "secoesLinha": 152,
        "colunasLinha": 154,
        "acoesLinha": 156,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-04",
        "titulo": "Customer check-in · Edit prescription",
        "linha": 168,
        "ancora": "s-04",
        "campos": [
          {
            "rotulo": "Distance · R · SPH",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 180
          },
          {
            "rotulo": "Distance · R · CYL",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 181
          },
          {
            "rotulo": "Distance · R · AXIS",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0",
            "linha": 182
          },
          {
            "rotulo": "Distance · L · SPH",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 183
          },
          {
            "rotulo": "Distance · L · CYL",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 184
          },
          {
            "rotulo": "Distance · L · AXIS",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0",
            "linha": 185
          },
          {
            "rotulo": "Reading · R · SPH",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 186
          },
          {
            "rotulo": "Reading · R · CYL",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 187
          },
          {
            "rotulo": "Reading · R · AXIS",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0",
            "linha": 188
          },
          {
            "rotulo": "Reading · L · SPH",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 189
          },
          {
            "rotulo": "Reading · L · CYL",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0,00",
            "linha": 190
          },
          {
            "rotulo": "Reading · L · AXIS",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 0",
            "linha": 191
          },
          {
            "rotulo": "Distance IPD",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 192
          },
          {
            "rotulo": "ADD",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 193
          },
          {
            "rotulo": "Reading IPD",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 194
          },
          {
            "rotulo": "Doctor / exam",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo in-store exam",
            "linha": 195
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 196
          }
        ],
        "acoes": [
          "Calculate from ADD",
          "Cancel",
          "Save prescription"
        ],
        "colunas": [
          "SPH",
          "CYL",
          "AXIS"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 172,
        "acoesLinha": 174,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-05",
        "titulo": "Customer check-in · Vendedor e itens",
        "linha": 200,
        "ancora": "s-05",
        "campos": [
          {
            "rotulo": "Seller",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Funcionário da filial, com indicação de cargo",
            "linha": 210
          },
          {
            "rotulo": "Scan a barcode or search by name",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome ou código de barras",
            "linha": 211
          },
          {
            "rotulo": "Categoria",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "All / Sunglasses / Optical frames / Accessories / Reading glasses / Sports glasses",
            "linha": 212
          }
        ],
        "acoes": [
          "Next",
          "Products",
          "Medical lenses",
          "Contact lenses",
          "Services",
          "Incluir item"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 204,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-06",
        "titulo": "Customer check-in · Seleção de lentes graduadas",
        "linha": 216,
        "ancora": "s-06",
        "campos": [
          {
            "rotulo": "Brand",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 226
          },
          {
            "rotulo": "Color",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 227
          },
          {
            "rotulo": "Type",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 228
          },
          {
            "rotulo": "Index",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 229
          },
          {
            "rotulo": "Design",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 230
          },
          {
            "rotulo": "Coating",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 231
          },
          {
            "rotulo": "Prescription",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Faixa de grau, com opção de usar o exame",
            "linha": 232
          },
          {
            "rotulo": "Olho",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Pair / Right / Left",
            "linha": 233
          },
          {
            "rotulo": "Distância",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Distance / Reading",
            "linha": 234
          },
          {
            "rotulo": "Price",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 235
          }
        ],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 220,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-07",
        "titulo": "Customer check-in · Carrinho de venda imediata",
        "linha": 239,
        "ancora": "s-07",
        "campos": [
          {
            "rotulo": "Quantity",
            "tipo": "controle por item",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 249
          },
          {
            "rotulo": "Discount (%)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 250
          },
          {
            "rotulo": "Amount due",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Demonstração em EGP",
            "linha": 251
          },
          {
            "rotulo": "Vendedor e preço unitário",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Por linha",
            "linha": 252
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 253
          },
          {
            "rotulo": "Closed by",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Caixa responsável",
            "linha": 254
          }
        ],
        "acoes": [
          "Less",
          "More",
          "Remove",
          "Finish & print",
          "Finish only",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 243,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-08",
        "titulo": "Pickups · Laboratório e retiradas",
        "linha": 258,
        "ancora": "s-08",
        "campos": [
          {
            "rotulo": "Name / phone / receipt number",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome, telefone ou número do recibo",
            "linha": 270
          }
        ],
        "acoes": [
          "Receipt",
          "Ready",
          "Send back to the lab",
          "Tell them it's ready on WhatsApp",
          "Deliver"
        ],
        "colunas": [],
        "secoes": [
          "In the lab",
          "Ready for pickup"
        ],
        "capturas": [],
        "secoesLinha": 262,
        "acoesLinha": 264,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-09",
        "titulo": "Expense categories",
        "linha": 274,
        "ancora": "s-09",
        "campos": [],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 278,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-10",
        "titulo": "Expenses",
        "linha": 284,
        "ancora": "s-10",
        "campos": [],
        "acoes": [
          "New expense"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 288,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-11",
        "titulo": "Expenses · New expense",
        "linha": 292,
        "ancora": "s-11",
        "campos": [
          {
            "rotulo": "Category",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Categoria da despesa",
            "linha": 302
          },
          {
            "rotulo": "Scope",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Daily (from the drawer) / Monthly",
            "linha": 303
          },
          {
            "rotulo": "Amount",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 304
          },
          {
            "rotulo": "Reason",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 305
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 306
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 296,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-12",
        "titulo": "Customer records",
        "linha": 310,
        "ancora": "s-12",
        "campos": [
          {
            "rotulo": "Search by name or phone",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 320
          }
        ],
        "acoes": [
          "Import from Excel",
          "New customer",
          "Edit",
          "Previous",
          "Next"
        ],
        "colunas": [
          "Nome",
          "Telefone",
          "Profissão",
          "Área",
          "Nascimento",
          "Visitas",
          "Última visita",
          "Ação"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 314,
        "acoesLinha": 316,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-13",
        "titulo": "Customer records · New customer",
        "linha": 324,
        "ancora": "s-13",
        "campos": [
          {
            "rotulo": "Customer name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 332
          },
          {
            "rotulo": "Customer mobile",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Máscara do ambiente egípcio",
            "linha": 333
          },
          {
            "rotulo": "Job",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 334
          },
          {
            "rotulo": "Birth date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 335
          },
          {
            "rotulo": "Area",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro Areas",
            "linha": 336
          }
        ],
        "acoes": [
          "Cancel",
          "Save customer"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 328,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-14",
        "titulo": "Customer records · Import from Excel",
        "linha": 340,
        "ancora": "s-14",
        "campos": [
          {
            "rotulo": "Upload file",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "Planilha de clientes",
            "linha": 348
          }
        ],
        "acoes": [
          "Template",
          "Upload file",
          "Cancel"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 344,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-15",
        "titulo": "Birthdays",
        "linha": 352,
        "ancora": "s-15",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-16",
        "titulo": "Areas",
        "linha": 360,
        "ancora": "s-16",
        "campos": [],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 364,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-17",
        "titulo": "Areas · Add",
        "linha": 368,
        "ancora": "s-17",
        "campos": [
          {
            "rotulo": "Area",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 376
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 372,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-18",
        "titulo": "Customer history",
        "linha": 380,
        "ancora": "s-18",
        "campos": [
          {
            "rotulo": "Customer phone number",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 388
          }
        ],
        "acoes": [
          "Search"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 384,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-19",
        "titulo": "Customer follow-up",
        "linha": 392,
        "ancora": "s-19",
        "campos": [
          {
            "rotulo": "Data",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 398
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-20",
        "titulo": "Employees",
        "linha": 402,
        "ancora": "s-20",
        "campos": [],
        "acoes": [
          "New employee"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 406,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-21",
        "titulo": "Employees · New employee",
        "linha": 410,
        "ancora": "s-21",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 418
          },
          {
            "rotulo": "Job",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 419
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 420
          },
          {
            "rotulo": "Monthly salary",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 421
          },
          {
            "rotulo": "Daily hours",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 422
          },
          {
            "rotulo": "Overtime hour factor",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 423
          },
          {
            "rotulo": "Days off per month",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 424
          },
          {
            "rotulo": "Hire date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 425
          },
          {
            "rotulo": "Vínculo com usuário",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Not linked",
            "linha": 426
          },
          {
            "rotulo": "Alternância de situação",
            "tipo": "alternância",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 427
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 414,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-22",
        "titulo": "Attendance",
        "linha": 431,
        "ancora": "s-22",
        "campos": [],
        "acoes": [
          "Check in"
        ],
        "colunas": [],
        "secoes": [
          "Not in yet",
          "On shift",
          "Left today"
        ],
        "capturas": [],
        "secoesLinha": 435,
        "acoesLinha": 437,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-23",
        "titulo": "Employee expenses",
        "linha": 443,
        "ancora": "s-23",
        "campos": [],
        "acoes": [
          "New expense"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 447,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-24",
        "titulo": "Deductions",
        "linha": 451,
        "ancora": "s-24",
        "campos": [],
        "acoes": [
          "New deduction"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 455,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-25",
        "titulo": "Payroll",
        "linha": 459,
        "ancora": "s-25",
        "campos": [
          {
            "rotulo": "Commission %",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 469
          },
          {
            "rotulo": "Overtime",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 470
          }
        ],
        "acoes": [
          "Selecionar registro"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 463,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-26",
        "titulo": "Products & services",
        "linha": 474,
        "ancora": "s-26",
        "campos": [
          {
            "rotulo": "Product name or barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 482
          },
          {
            "rotulo": "Categoria",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 483
          }
        ],
        "acoes": [
          "Products",
          "Services",
          "All",
          "Import from Excel",
          "New product"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 478,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-27",
        "titulo": "Products & services · New product",
        "linha": 487,
        "ancora": "s-27",
        "campos": [
          {
            "rotulo": "Product name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 497
          },
          {
            "rotulo": "Categoria",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 498
          },
          {
            "rotulo": "Barcode",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 499
          },
          {
            "rotulo": "Wholesale price",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 500
          },
          {
            "rotulo": "Sale price",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 501
          },
          {
            "rotulo": "Reorder level",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 502
          },
          {
            "rotulo": "Opening quantity in branch",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 503
          },
          {
            "rotulo": "Branch",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 504
          }
        ],
        "acoes": [
          "Generate barcode",
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 491,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-28",
        "titulo": "Medical lens types",
        "linha": 508,
        "ancora": "s-28",
        "campos": [
          {
            "rotulo": "Atributo",
            "tipo": "seletor de aba",
            "obrigatorio": "Não indicada",
            "formato": "Brand / Color / Type / Index / Design / Coating",
            "linha": 516
          }
        ],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 512,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-29",
        "titulo": "Medical lens types · Add",
        "linha": 520,
        "ancora": "s-29",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 528
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 524,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-30",
        "titulo": "Lens measures",
        "linha": 532,
        "ancora": "s-30",
        "campos": [],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 536,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-31",
        "titulo": "Lens measures · Add",
        "linha": 540,
        "ancora": "s-31",
        "campos": [
          {
            "rotulo": "Measure name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 548
          },
          {
            "rotulo": "SPH from",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 549
          },
          {
            "rotulo": "SPH to",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 550
          },
          {
            "rotulo": "CYL from",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 551
          },
          {
            "rotulo": "CYL to",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 552
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 544,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-32",
        "titulo": "Medical lenses · Preços",
        "linha": 556,
        "ancora": "s-32",
        "campos": [
          {
            "rotulo": "Search combinations",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 564
          }
        ],
        "acoes": [
          "New price"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 560,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-33",
        "titulo": "Medical lenses · New price",
        "linha": 568,
        "ancora": "s-33",
        "campos": [
          {
            "rotulo": "Brand",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 578
          },
          {
            "rotulo": "Color",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 579
          },
          {
            "rotulo": "Type",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 580
          },
          {
            "rotulo": "Index",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 581
          },
          {
            "rotulo": "Design",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 582
          },
          {
            "rotulo": "Coating",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 583
          },
          {
            "rotulo": "Prescription",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Faixa de grau",
            "linha": 584
          },
          {
            "rotulo": "Cost price (per lens)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 585
          },
          {
            "rotulo": "Sale price (per lens)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 586
          },
          {
            "rotulo": "Alternância",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 587
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 572,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-34",
        "titulo": "Contact lens types",
        "linha": 591,
        "ancora": "s-34",
        "campos": [
          {
            "rotulo": "Atributo",
            "tipo": "seletor de aba",
            "obrigatorio": "Não indicada",
            "formato": "Brand / Color / Type",
            "linha": 599
          }
        ],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 595,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-35",
        "titulo": "Contact lens types · Add",
        "linha": 603,
        "ancora": "s-35",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 611
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 607,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-36",
        "titulo": "Contact lenses · Preços",
        "linha": 615,
        "ancora": "s-36",
        "campos": [
          {
            "rotulo": "Search combinations",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 623
          }
        ],
        "acoes": [
          "New price"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 619,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-37",
        "titulo": "Contact lenses · New price",
        "linha": 627,
        "ancora": "s-37",
        "campos": [
          {
            "rotulo": "Combinação de atributos",
            "tipo": "seletores",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 635
          },
          {
            "rotulo": "Cost price (per lens)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 636
          },
          {
            "rotulo": "Sale price (per lens)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 637
          },
          {
            "rotulo": "Alternância",
            "tipo": "switch",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 638
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 631,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-38",
        "titulo": "Attendance log",
        "linha": 642,
        "ancora": "s-38",
        "campos": [
          {
            "rotulo": "Data",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 648
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-39",
        "titulo": "Schedule",
        "linha": 652,
        "ancora": "s-39",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-40",
        "titulo": "Stock & products · Stock",
        "linha": 660,
        "ancora": "s-40",
        "campos": [
          {
            "rotulo": "Search by name or barcode",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 668
          },
          {
            "rotulo": "Low stock only",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 669
          }
        ],
        "acoes": [
          "Stock",
          "Stock value",
          "Item card",
          "Movements",
          "Counts",
          "Branch transfers"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 664,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-41",
        "titulo": "Stock & products · Stock value",
        "linha": 673,
        "ancora": "s-41",
        "campos": [
          {
            "rotulo": "Search by name",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 683
          },
          {
            "rotulo": "Tamanho da página",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "25 inicial",
            "linha": 684
          }
        ],
        "acoes": [
          "Export Excel",
          "Print",
          "Previous",
          "Next"
        ],
        "colunas": [
          "Product",
          "Quantity",
          "Value (wholesale)",
          "Value (optics)"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 677,
        "acoesLinha": 679,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-42",
        "titulo": "Stock & products · Item card",
        "linha": 688,
        "ancora": "s-42",
        "campos": [
          {
            "rotulo": "Item",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Produto da filial",
            "linha": 698
          }
        ],
        "acoes": [
          "Close"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 692,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-43",
        "titulo": "Stock & products · Movements",
        "linha": 702,
        "ancora": "s-43",
        "campos": [
          {
            "rotulo": "De",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 712
          },
          {
            "rotulo": "Até",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 713
          },
          {
            "rotulo": "All movements",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 714
          },
          {
            "rotulo": "Tamanho da página",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 715
          }
        ],
        "acoes": [
          "Export Excel",
          "Previous",
          "Next"
        ],
        "colunas": [
          "Date",
          "Product",
          "Movement",
          "Quantity",
          "Stock",
          "Description",
          "User"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 706,
        "acoesLinha": 708,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-44",
        "titulo": "Stock & products · Counts",
        "linha": 719,
        "ancora": "s-44",
        "campos": [],
        "acoes": [
          "New count"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 723,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-45",
        "titulo": "Stock & products · New count",
        "linha": 727,
        "ancora": "s-45",
        "campos": [],
        "acoes": [
          "Back",
          "Start count"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 731,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-46",
        "titulo": "Stock & products · Branch transfers",
        "linha": 737,
        "ancora": "s-46",
        "campos": [],
        "acoes": [
          "New transfer"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 741,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-47",
        "titulo": "Stock & products · New transfer",
        "linha": 745,
        "ancora": "s-47",
        "campos": [
          {
            "rotulo": "Filial de origem",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Filial ativa",
            "linha": 755
          }
        ],
        "acoes": [
          "Cancel",
          "Transfer"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 749,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-48",
        "titulo": "Sales & receipts",
        "linha": 759,
        "ancora": "s-48",
        "campos": [
          {
            "rotulo": "Receipt number",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 767
          }
        ],
        "acoes": [
          "Search",
          "Receipt",
          "Returns & voids"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 763,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-49",
        "titulo": "Supplier accounts",
        "linha": 771,
        "ancora": "s-49",
        "campos": [],
        "acoes": [
          "Amount-only supplier invoice",
          "Purchase invoice",
          "Return to supplier",
          "Supplier payment",
          "New supplier"
        ],
        "colunas": [],
        "secoes": [
          "Suppliers",
          "Purchase invoices (last two months)"
        ],
        "capturas": [],
        "secoesLinha": 775,
        "acoesLinha": 777,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-50",
        "titulo": "Supplier accounts · New supplier",
        "linha": 781,
        "ancora": "s-50",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 789
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 790
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 791
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 785,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-51",
        "titulo": "Supplier accounts · Purchase invoice",
        "linha": 795,
        "ancora": "s-51",
        "campos": [
          {
            "rotulo": "Supplier",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 805
          },
          {
            "rotulo": "Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 806
          },
          {
            "rotulo": "Supplier invoice no.",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 807
          },
          {
            "rotulo": "Paid now",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 808
          },
          {
            "rotulo": "From today's drawer",
            "tipo": "alternância",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 809
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 810
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 811
          }
        ],
        "acoes": [
          "Cancel",
          "Record"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 799,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-52",
        "titulo": "Supplier accounts · Amount-only invoice",
        "linha": 815,
        "ancora": "s-52",
        "campos": [],
        "acoes": [
          "Cancel",
          "Record"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 819,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-53",
        "titulo": "Supplier accounts · Return to supplier",
        "linha": 825,
        "ancora": "s-53",
        "campos": [
          {
            "rotulo": "Supplier",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 833
          },
          {
            "rotulo": "Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 834
          },
          {
            "rotulo": "Supplier invoice no.",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 835
          },
          {
            "rotulo": "Received from the supplier",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 836
          },
          {
            "rotulo": "From today's drawer",
            "tipo": "alternância",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 837
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 838
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 839
          }
        ],
        "acoes": [
          "Cancel",
          "Record"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 829,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-54",
        "titulo": "Supplier accounts · Supplier payment",
        "linha": 843,
        "ancora": "s-54",
        "campos": [
          {
            "rotulo": "Supplier",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 851
          },
          {
            "rotulo": "Direção do pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "We paid the supplier / The supplier refunded us",
            "linha": 852
          },
          {
            "rotulo": "Amount",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 853
          },
          {
            "rotulo": "Date",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 854
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 855
          },
          {
            "rotulo": "Alternância de caixa",
            "tipo": "alternância",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 856
          },
          {
            "rotulo": "Notes",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 857
          }
        ],
        "acoes": [
          "Cancel",
          "Record"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 847,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-55",
        "titulo": "Notes & shortages",
        "linha": 861,
        "ancora": "s-55",
        "campos": [
          {
            "rotulo": "Item / subject",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 869
          },
          {
            "rotulo": "Details",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 870
          }
        ],
        "acoes": [
          "Add"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 865,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-56",
        "titulo": "Daily report",
        "linha": 874,
        "ancora": "s-56",
        "campos": [
          {
            "rotulo": "Data",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 884
          }
        ],
        "acoes": [
          "Today's customers",
          "Employees",
          "Print"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 878,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-57",
        "titulo": "Monthly statistics",
        "linha": 888,
        "ancora": "s-57",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Month / Today / This week / Last 30 days / Last 3 months / This year / Custom range",
            "linha": 896
          }
        ],
        "acoes": [
          "Print"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 892,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-58",
        "titulo": "Monthly accounts - view",
        "linha": 900,
        "ancora": "s-58",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Month / Today / This week / Last 30 days / Last 3 months / This year / Custom range",
            "linha": 906
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-59",
        "titulo": "Yearly totals",
        "linha": 910,
        "ancora": "s-59",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-60",
        "titulo": "Customer insights",
        "linha": 916,
        "ancora": "s-60",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-61",
        "titulo": "Supplier statistics",
        "linha": 922,
        "ancora": "s-61",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-62",
        "titulo": "Product & service lapse analysis",
        "linha": 928,
        "ancora": "s-62",
        "campos": [
          {
            "rotulo": "Tipo",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Products / Services",
            "linha": 936
          }
        ],
        "acoes": [
          "Products",
          "Services"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 932,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-63",
        "titulo": "Control panel · Users & devices",
        "linha": 940,
        "ancora": "s-63",
        "campos": [
          {
            "rotulo": "All branches",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 950
          },
          {
            "rotulo": "Mensagem de notificação",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 951
          },
          {
            "rotulo": "Usuário destinatário",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 952
          }
        ],
        "acoes": [
          "Add user (indisponível)",
          "Edit",
          "Disable",
          "Refresh",
          "To selected",
          "To everyone",
          "More"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 944,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-64",
        "titulo": "Control panel · Permissions",
        "linha": 956,
        "ancora": "s-64",
        "campos": [
          {
            "rotulo": "Grupo / filial",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "HQ observado",
            "linha": 966
          }
        ],
        "acoes": [
          "Permissions"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 960,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-65",
        "titulo": "Control panel · Branches & store",
        "linha": 970,
        "ancora": "s-65",
        "campos": [
          {
            "rotulo": "Name",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 978
          },
          {
            "rotulo": "Phone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 979
          },
          {
            "rotulo": "Address",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 980
          },
          {
            "rotulo": "Email",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 981
          },
          {
            "rotulo": "Facebook page",
            "tipo": "URL",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 982
          },
          {
            "rotulo": "Instagram",
            "tipo": "URL",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 983
          },
          {
            "rotulo": "TikTok",
            "tipo": "URL",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 984
          }
        ],
        "acoes": [
          "Edit",
          "Google review",
          "Delete",
          "New branch",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 974,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-66",
        "titulo": "Control panel · Security",
        "linha": 988,
        "ancora": "s-66",
        "campos": [
          {
            "rotulo": "Requisito de verificação",
            "tipo": "controle",
            "obrigatorio": "Não indicada",
            "formato": "Require for everyone",
            "linha": 998
          }
        ],
        "acoes": [
          "Require for everyone"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 992,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-67",
        "titulo": "Control panel · Sign-in screen",
        "linha": 1002,
        "ancora": "s-67",
        "campos": [
          {
            "rotulo": "Notice from management",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1010
          },
          {
            "rotulo": "Notice in English",
            "tipo": "texto longo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1011
          },
          {
            "rotulo": "Exibição das mensagens",
            "tipo": "alternâncias",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1012
          }
        ],
        "acoes": [
          "Save notice",
          "New quote",
          "Edit",
          "Delete"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1006,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-68",
        "titulo": "Control panel · Activity log",
        "linha": 1016,
        "ancora": "s-68",
        "campos": [
          {
            "rotulo": "De",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1024
          },
          {
            "rotulo": "Até",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1025
          },
          {
            "rotulo": "Search",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Nome do cliente, número do recibo",
            "linha": 1026
          },
          {
            "rotulo": "All",
            "tipo": "filtro",
            "obrigatorio": "Opcional para a consulta",
            "formato": "—",
            "linha": 1027
          }
        ],
        "acoes": [
          "All"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1020,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-69",
        "titulo": "Expense categories · Add",
        "linha": 1031,
        "ancora": "s-69",
        "campos": [
          {
            "rotulo": "Category",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 1039
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1035,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-70",
        "titulo": "Employee expenses · New expense",
        "linha": 1043,
        "ancora": "s-70",
        "campos": [
          {
            "rotulo": "Employee",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Funcionário da filial",
            "linha": 1053
          },
          {
            "rotulo": "Scope",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Daily (from the drawer) / Monthly",
            "linha": 1054
          },
          {
            "rotulo": "Amount",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1055
          },
          {
            "rotulo": "Reason",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1056
          },
          {
            "rotulo": "Meio de pagamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cash / Card / InstaPay / Wallet",
            "linha": 1057
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1047,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-71",
        "titulo": "Deductions · New deduction",
        "linha": 1061,
        "ancora": "s-71",
        "campos": [
          {
            "rotulo": "Employee",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Funcionário da filial",
            "linha": 1071
          },
          {
            "rotulo": "Days",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1072
          },
          {
            "rotulo": "Hours",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 1073
          },
          {
            "rotulo": "Reason",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo late",
            "linha": 1074
          }
        ],
        "acoes": [
          "Cancel",
          "Save"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1065,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-72",
        "titulo": "Pickups · Receipt",
        "linha": 1078,
        "ancora": "s-72",
        "campos": [
          {
            "rotulo": "Receipt no.",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1090
          },
          {
            "rotulo": "Filial e data/hora",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1091
          },
          {
            "rotulo": "Customer",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1092
          },
          {
            "rotulo": "Telefone do cliente",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1093
          },
          {
            "rotulo": "Cashier",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1094
          },
          {
            "rotulo": "Itens",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Descrição, opção por olho/distância e vendedor por linha",
            "linha": 1095
          },
          {
            "rotulo": "Total",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1096
          },
          {
            "rotulo": "Amount due",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1097
          },
          {
            "rotulo": "Paid at receipt time",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Valor e meio",
            "linha": 1098
          },
          {
            "rotulo": "Balance due",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1099
          },
          {
            "rotulo": "Etapa",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "In the lab no exemplo",
            "linha": 1100
          },
          {
            "rotulo": "Time",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Data prevista",
            "linha": 1101
          },
          {
            "rotulo": "Prescription",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Nome e grade histórica",
            "linha": 1102
          },
          {
            "rotulo": "Distance IPD",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1103
          },
          {
            "rotulo": "User",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 1104
          }
        ],
        "acoes": [
          "Print (customer + lab)",
          "Close"
        ],
        "colunas": [
          "Olho",
          "SPH",
          "CYL",
          "AXIS"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 1082,
        "acoesLinha": 1084,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Fechamento com lentes ou serviço",
        "linha": 1110,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Adiantamento, meio de pagamento, data de retirada e saldo. O pedido segue para o laboratório e a parcela final entra no caixa na retirada.",
          "[Módulo oficial](https://brnamgy.com/modules/optics) e ajuda do balcão"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Receita congelada no recibo",
        "linha": 1111,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "O fornecedor informa que a prescrição associada ao fechar o recibo permanece no histórico, mesmo se a ficha passar por novo exame.",
          "[Módulo oficial](https://brnamgy.com/modules/optics)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Contas por fornecedor e etiquetas",
        "linha": 1112,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fatura por itens, fatura de laboratório apenas pelo valor e extrato por fornecedor. Etiquetas de código de barras em quatro tamanhos.",
          "[Módulo oficial](https://brnamgy.com/modules/optics)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Folha da equipe",
        "linha": 1113,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Presença, comissão por linha, horas extras, adiantamentos e deduções compõem o cálculo. A fonte descreve prevenção de pagamento duplicado por competência.",
          "[Módulo oficial](https://brnamgy.com/modules/optics)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Outras lojas e perfis",
        "linha": 1114,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "O catálogo indica planos Starter, Business e Pro com diferenças de filiais, usuários, estoque e relatórios. A demo exibe visão central e filial ativa.",
          "[Planos oficiais](https://brnamgy.com/pricing)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "Foram inspecionados estados navegáveis e campos acessíveis no perfil Manager. Os formulários de cliente, despesas de funcionário e deduções foram abertos. Devolução de venda, inventário concluído, detalhes de transferência, relatórios avançados e limites dos demais perfis ainda pedem conferência complementar.",
        "linha": 1136
      },
      {
        "texto": "A tabela usa os rótulos em inglês quando disponíveis. A operação da demo usa EGP e meios de pagamento estrangeiros.",
        "linha": 1137
      },
      {
        "texto": "Fechamento, envio externo, alteração de conta e gravação no ambiente compartilhado não foram executados. A compra/baixa automática, o efeito financeiro do adiantamento e a devolução ficaram documentados pela interface e pelo fornecedor.",
        "linha": 1138
      }
    ],
    "complementos": [
      {
        "secao": "Referências visuais oficiais",
        "texto": "## Referências visuais oficiais",
        "linha": 1116
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Atendimento e receita](https://brnamgy.com/site/shots/optics-pos-en.jpg)",
        "linha": 1118
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Laboratório e retiradas](https://brnamgy.com/site/shots/optics-lab-en.jpg)",
        "linha": 1119
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Catálogo de lentes](https://brnamgy.com/site/shots/optics-lenses-en.jpg)",
        "linha": 1120
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 1122
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Filial → cliente → histórico de receita → vendedor → item.** O balcão pede filial. O telefone recupera o cadastro compartilhado, o histórico e a receita atual. A edição tem longe/leitura, SPH, CYL, AXIS, IPD e ADD. O vendedor é associado ao item para comissão. Produtos usam estoque local e lente usa combinação de catálogo, faixa e preço.",
        "linha": 1124
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Carrinho imediato → fechamento.** Após inserir um produto fictício, o carrinho habilitou desconto percentual, meio, caixa responsável e opções de finalizar com ou sem impressão. A interface mostrou pagamento integral e entrega imediata nesse caso. O fluxo foi interrompido antes da finalização.",
        "linha": 1126
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Lente ou serviço → laboratório → retirada.** A ajuda inline indica fechamento com pagamento inicial e data, entrada em laboratório e reconhecimento do restante no dia da entrega. A lista Pickups separa laboratório de pronto, oferece retorno ao laboratório e apresenta a ação de WhatsApp no estado apropriado. Um recibo de exemplo com armação e lente mostrou adiantamento em dinheiro, saldo, prazo e receita. A confirmação de retirada com saldo não foi executada.",
        "linha": 1128
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Compra por itens → saldo local → movimento → relatório.** Faturas de compra e devolução têm filial, fornecedor, data, referência, pagamento e opção de caixa do dia. Saldo, valorização, ficha, movimentações, contagens e transferências têm abas próprias. A fonte oficial descreve faturas de laboratório somente por valor, sem entrada de peças.",
        "linha": 1130
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Equipe → caixa → folha.** O balcão diferencia vendedor da linha e caixa que fecha. Presença, despesas do funcionário, deduções e folha têm destinos próprios. A fonte oficial liga presenças e horas extras a pagamentos e comissão, além de deduções e adiantamentos.",
        "linha": 1132
      }
    ]
  },
  {
    "id": "fragasoft",
    "nome": "ÓTICAS (Fragasoft)",
    "fonte": "Sistemas/Analises/oticas/fragasoft/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Apresentação do produto",
        "linha": 80,
        "ancora": "p-01",
        "campos": [],
        "acoes": [
          "Ver demonstração",
          "Entrar",
          "Ver vídeo demonstrativo",
          "Consultar preço"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 84,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Entrada da demonstração",
        "linha": 90,
        "ancora": "p-02",
        "campos": [
          {
            "rotulo": "Login ou Email",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Preenchido na opção Demo",
            "linha": 98
          },
          {
            "rotulo": "Senha",
            "tipo": "senha",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Mascarada",
            "linha": 99
          },
          {
            "rotulo": "Demo",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "Marcado no link oficial",
            "linha": 100
          }
        ],
        "acoes": [
          "Português",
          "Mostrar senha",
          "Entrar",
          "Esqueceu sua senha?",
          "Criar nova conta"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 94,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Início · Painel Principal",
        "linha": 104,
        "ancora": "s-01",
        "campos": [],
        "acoes": [
          "Atalhos dos módulos"
        ],
        "colunas": [],
        "secoes": [
          "Painel Principal",
          "Cobranças e Recebimentos",
          "Status dos Clientes",
          "Saúde da Empresa"
        ],
        "capturas": [],
        "secoesLinha": 108,
        "acoesLinha": 110,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "Preço da Lente",
        "linha": 116,
        "ancora": "s-02",
        "campos": [
          {
            "rotulo": "Grau esférico (sem o sinal)",
            "tipo": "controle deslizante",
            "obrigatorio": "Não indicada",
            "formato": "0 a 12, passo 0,25",
            "linha": 128
          },
          {
            "rotulo": "Custo da armação (R$)",
            "tipo": "controle deslizante",
            "obrigatorio": "Não indicada",
            "formato": "0 a 3.000, passo 20",
            "linha": 129
          },
          {
            "rotulo": "Tipo de lente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Visão simples / Multifocal / Bifocal",
            "linha": 130
          },
          {
            "rotulo": "Tratamentos",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Nenhum / Antirreflexo / Antirreflexo + fotossensível",
            "linha": 131
          },
          {
            "rotulo": "Preço base da lente",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Mínimo 0, passo 0,01",
            "linha": 132
          },
          {
            "rotulo": "Custo do laboratório por par",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Mínimo 0, passo 0,01",
            "linha": 133
          },
          {
            "rotulo": "Markup da armação (%)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "Mínimo 0, passo 0,01",
            "linha": 134
          },
          {
            "rotulo": "Total do óculos",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Lentes + armação",
            "linha": 135
          },
          {
            "rotulo": "Lucro e margem",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Indicadores internos",
            "linha": 136
          }
        ],
        "acoes": [
          "Restaurar padrão",
          "Gerar orçamento (PDF)",
          "Compartilhar"
        ],
        "colunas": [],
        "secoes": [
          "A receita",
          "Meus custos e preço de venda"
        ],
        "capturas": [],
        "secoesLinha": 120,
        "acoesLinha": 122,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Receitas e Armações",
        "linha": 140,
        "ancora": "s-03",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 150
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Imprimir",
          "Enviar por e-mail",
          "Zap"
        ],
        "colunas": [
          "#",
          "Receita",
          "Cliente",
          "Validade da receita",
          "Valor do óculos",
          "Status",
          "Grau OD",
          "Grau OE",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 144,
        "acoesLinha": 146,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-04",
        "titulo": "Pedidos no Laboratório",
        "linha": 154,
        "ancora": "s-04",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 164
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Imprimir",
          "Enviar por e-mail",
          "Zap",
          "Emitir NFS-e"
        ],
        "colunas": [
          "#",
          "Pedido",
          "Cliente",
          "Enviado ao laboratório em",
          "Custo do laboratório (R$)",
          "Status",
          "Laboratório",
          "Previsão de chegada na loja",
          "Andamento no laboratório",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 158,
        "acoesLinha": 160,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-05",
        "titulo": "Garantia e Revisão",
        "linha": 168,
        "ancora": "s-05",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 178
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Imprimir",
          "Enviar por e-mail",
          "Zap",
          "Emitir NFS-e"
        ],
        "colunas": [
          "#",
          "Óculos",
          "Cliente",
          "Frequência da revisão",
          "Próxima revisão",
          "Valor cobrado",
          "Status",
          "Garantia até",
          "Uso da garantia",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 172,
        "acoesLinha": 174,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-06",
        "titulo": "Acompanhe seu Óculos",
        "linha": 182,
        "ancora": "s-06",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 194
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Imprimir",
          "Enviar por e-mail",
          "Zap",
          "Abrir link",
          "QR para imprimir e colar"
        ],
        "colunas": [
          "#",
          "Óculos",
          "Cliente",
          "Link",
          "Código",
          "Acessos",
          "Status",
          "Etapa mostrada ao cliente",
          "Previsão para retirar",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 186,
        "acoesLinha": 188,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-07",
        "titulo": "Agenda e OS",
        "linha": 198,
        "ancora": "s-07",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 208
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Fotos do serviço",
          "OS",
          "Enviar por e-mail",
          "Zap",
          "Emitir NFS-e"
        ],
        "colunas": [
          "#",
          "Título",
          "Serviço",
          "Cliente",
          "Data e hora",
          "Status",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 202,
        "acoesLinha": 204,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-08",
        "titulo": "Clientes",
        "linha": 212,
        "ancora": "s-08",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 222
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "#",
          "Nome",
          "Razão social",
          "CPF/CNPJ",
          "WhatsApp",
          "Cidade",
          "Ativo",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 216,
        "acoesLinha": 218,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-09",
        "titulo": "Fornecedores",
        "linha": 226,
        "ancora": "s-09",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 236
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "#",
          "Nome",
          "Razão social",
          "CNPJ/CPF",
          "WhatsApp",
          "Segmento",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 230,
        "acoesLinha": 232,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-10",
        "titulo": "Funcionários",
        "linha": 240,
        "ancora": "s-10",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 250
          }
        ],
        "acoes": [
          "+ Novo"
        ],
        "colunas": [
          "#",
          "Nome",
          "Função",
          "CPF",
          "Telefone",
          "Comissão (%)",
          "Ativo",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 244,
        "acoesLinha": 246,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-11",
        "titulo": "Anexos",
        "linha": 254,
        "ancora": "s-11",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 264
          }
        ],
        "acoes": [
          "Enviar arquivo/foto",
          "+ Novo"
        ],
        "colunas": [
          "#",
          "Arquivo",
          "Caminho",
          "URL",
          "Origem",
          "Seq de origem",
          "Tipo (MIME)",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 258,
        "acoesLinha": 260,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-12",
        "titulo": "Mapas e Rotas",
        "linha": 268,
        "ancora": "s-12",
        "campos": [],
        "acoes": [
          "Abrir no mapa"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 272,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-13",
        "titulo": "Otimização de Rotas",
        "linha": 278,
        "ancora": "s-13",
        "campos": [
          {
            "rotulo": "Data",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "Vazio inclui todas as OS em aberto",
            "linha": 290
          },
          {
            "rotulo": "Origem (base)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Endereço da base",
            "linha": 291
          },
          {
            "rotulo": "Veículos",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 292
          },
          {
            "rotulo": "Provedor",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Mock (teste) / Google Maps",
            "linha": 293
          },
          {
            "rotulo": "Método",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "provider / heurístico",
            "linha": 294
          }
        ],
        "acoes": [
          "Planejar rota",
          "Mostrar senha"
        ],
        "colunas": [],
        "secoes": [
          "Planejamento",
          "Config"
        ],
        "capturas": [],
        "secoesLinha": 282,
        "acoesLinha": 284,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-14",
        "titulo": "Fechamento Mensal · Painel",
        "linha": 298,
        "ancora": "s-14",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "controle de mês",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 306
          },
          {
            "rotulo": "Receitas",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 307
          },
          {
            "rotulo": "Despesas",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 308
          },
          {
            "rotulo": "Saldo",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 309
          }
        ],
        "acoes": [
          "Mês anterior",
          "Mês seguinte",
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
        "secoes": [],
        "capturas": [],
        "acoesLinha": 302,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-15",
        "titulo": "Cobrança",
        "linha": 313,
        "ancora": "s-15",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 323
          }
        ],
        "acoes": [
          "+ Novo"
        ],
        "colunas": [
          "#",
          "Cliente",
          "Referência",
          "Valor (R$)",
          "Meio",
          "Vencimento",
          "Status",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 317,
        "acoesLinha": 319,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-16",
        "titulo": "Contas a Receber",
        "linha": 327,
        "ancora": "s-16",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 337
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Régua Pix",
          "Cobrar Pix",
          "Recibo",
          "Enviar por e-mail",
          "Zap",
          "Emitir NFS-e"
        ],
        "colunas": [
          "#",
          "Cliente",
          "Descrição",
          "Valor (R$)",
          "Vencimento",
          "Status",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 331,
        "acoesLinha": 333,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-17",
        "titulo": "Contas a Pagar",
        "linha": 341,
        "ancora": "s-17",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 351
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "#",
          "Fornecedor",
          "Descrição",
          "Valor (R$)",
          "Vencimento",
          "Status",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 345,
        "acoesLinha": 347,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-18",
        "titulo": "Controle de Caixa",
        "linha": 355,
        "ancora": "s-18",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 365
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "#",
          "Data",
          "Tipo",
          "Descrição",
          "Valor (R$)",
          "Saldo",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 359,
        "acoesLinha": 361,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-19",
        "titulo": "Notas Fiscais",
        "linha": 369,
        "ancora": "s-19",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 381
          }
        ],
        "acoes": [
          "Enviar ao contador",
          "Config. Fiscal",
          "Emissor Nacional",
          "Portal NFS-e da Prefeitura",
          "+ Novo"
        ],
        "colunas": [
          "#",
          "Cliente",
          "Tipo",
          "Número",
          "Valor (R$)",
          "Status",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 373,
        "acoesLinha": 375,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-20",
        "titulo": "Nota de Produto (NF-e)",
        "linha": 385,
        "ancora": "s-20",
        "campos": [
          {
            "rotulo": "Ambiente",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "Homologação (teste)",
            "linha": 397
          }
        ],
        "acoes": [
          "Configuração NF-e",
          "+ Emitir NF-e"
        ],
        "colunas": [
          "Nº",
          "Valor",
          "Status",
          "Ambiente",
          "Chave / motivo",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 389,
        "acoesLinha": 391,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-21",
        "titulo": "Relatórios",
        "linha": 401,
        "ancora": "s-21",
        "campos": [],
        "acoes": [
          "Contas a Receber em aberto",
          "Contas a Pagar em aberto",
          "Recebimentos realizados",
          "Fluxo de Caixa",
          "Agenda e OS",
          "Relação de Clientes"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 405,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-22",
        "titulo": "Usuários",
        "linha": 411,
        "ancora": "s-22",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 421
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "#",
          "Nome",
          "Login",
          "E-mail",
          "Papel de acesso",
          "Ativo",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 415,
        "acoesLinha": 417,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-23",
        "titulo": "Meus Dados",
        "linha": 425,
        "ancora": "s-23",
        "campos": [
          {
            "rotulo": "Empresa",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 435
          },
          {
            "rotulo": "Login",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 436
          },
          {
            "rotulo": "Sistema",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 437
          },
          {
            "rotulo": "Tenant (Seq)",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 438
          },
          {
            "rotulo": "Situação",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 439
          },
          {
            "rotulo": "Acessos",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 440
          },
          {
            "rotulo": "Tipo de conta",
            "tipo": "leitura",
            "obrigatorio": "Derivado ou somente leitura",
            "formato": "—",
            "linha": 441
          }
        ],
        "acoes": [
          "Pôr o logo"
        ],
        "colunas": [],
        "secoes": [
          "Dados da conta"
        ],
        "capturas": [],
        "secoesLinha": 429,
        "acoesLinha": 431,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-24",
        "titulo": "Minha assinatura",
        "linha": 445,
        "ancora": "s-24",
        "campos": [],
        "acoes": [
          "Cancelar assinatura (desabilitado)"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 449,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-25",
        "titulo": "Configurações",
        "linha": 455,
        "ancora": "s-25",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Texto livre",
            "linha": 467
          },
          {
            "rotulo": "Chave Pix (recebimentos)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "CPF, CNPJ, e-mail ou celular",
            "linha": 468
          },
          {
            "rotulo": "Dados bancários (depósito)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Banco, agência e conta",
            "linha": 469
          },
          {
            "rotulo": "Validade do orçamento (dias)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo 7",
            "linha": 470
          },
          {
            "rotulo": "Régua de cobrança automática",
            "tipo": "alternância",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 471
          },
          {
            "rotulo": "WhatsApp de avisos",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 472
          },
          {
            "rotulo": "E-mail p/ orçamentos",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 473
          }
        ],
        "acoes": [
          "+ Novo",
          "Editar",
          "Excluir",
          "Criar variáveis padrão",
          "E-mail próprio",
          "Menu"
        ],
        "colunas": [
          "Variável",
          "Valor",
          "Descrição",
          "Ações"
        ],
        "secoes": [
          "Cobrança e Pix",
          "Comunicação",
          "Variáveis avançadas"
        ],
        "capturas": [],
        "secoesLinha": 459,
        "colunasLinha": 461,
        "acoesLinha": 463,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-26",
        "titulo": "Receitas e Armações · Novo",
        "linha": 477,
        "ancora": "s-26",
        "campos": [
          {
            "rotulo": "Receita",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 487
          },
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 488
          },
          {
            "rotulo": "Armação (marca, modelo, cor e tamanho)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 489
          },
          {
            "rotulo": "Data da receita",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 490
          },
          {
            "rotulo": "Validade da receita",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 491
          },
          {
            "rotulo": "Valor do óculos (R$)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 492
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Ativo / Inativo",
            "linha": 493
          },
          {
            "rotulo": "Grau OD — direito (esf. cil. eixo)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 494
          },
          {
            "rotulo": "Grau OE — esquerdo (esf. cil. eixo)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 495
          },
          {
            "rotulo": "Adição para perto",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo +2,00",
            "linha": 496
          },
          {
            "rotulo": "DNP em mm",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "Exemplo OD 31 / OE 32",
            "linha": 497
          },
          {
            "rotulo": "Altura de montagem em mm (multifocal)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 498
          },
          {
            "rotulo": "Armação da loja ou do cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Da loja / Do cliente (troca de lentes)",
            "linha": 499
          },
          {
            "rotulo": "Médico da receita (nome e CRM)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 500
          },
          {
            "rotulo": "Observações",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 501
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 481,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-27",
        "titulo": "Pedidos no Laboratório · Novo",
        "linha": 505,
        "ancora": "s-27",
        "campos": [
          {
            "rotulo": "Pedido",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 515
          },
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 516
          },
          {
            "rotulo": "Enviado ao laboratório em",
            "tipo": "data e hora",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 517
          },
          {
            "rotulo": "Nº do pedido no laboratório",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 518
          },
          {
            "rotulo": "Custo do laboratório (R$)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 519
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Agendado / Concluído / Cancelado",
            "linha": 520
          },
          {
            "rotulo": "Laboratório",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 521
          },
          {
            "rotulo": "Tipo de lente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Visão simples / Multifocal / Bifocal / Ocupacional",
            "linha": 522
          },
          {
            "rotulo": "Material / índice da lente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Resina 1.50 / 1.56 / Policarbonato 1.59 / Trivex / Alto índice 1.60 / 1.67 / 1.74 / Outro",
            "linha": 523
          },
          {
            "rotulo": "Tratamento",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Nenhum / Antirreflexo / Antirreflexo + filtro azul / Fotossensível / Antirreflexo + fotossensível / Coloração / polarizado / Outro",
            "linha": 524
          },
          {
            "rotulo": "Quem monta as lentes",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Laboratório (armação foi junto) / Loja (vieram só as lentes)",
            "linha": 525
          },
          {
            "rotulo": "Previsão de chegada na loja",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 526
          },
          {
            "rotulo": "Andamento no laboratório",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Enviado / Em produção / Pronto no laboratório / Recebido na loja / Voltou para refazer",
            "linha": 527
          },
          {
            "rotulo": "Observações",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 528
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 509,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-28",
        "titulo": "Garantia e Revisão · Novo",
        "linha": 532,
        "ancora": "s-28",
        "campos": [
          {
            "rotulo": "Óculos",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 542
          },
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 543
          },
          {
            "rotulo": "Frequência da revisão",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Mensal / Trimestral / Semestral / Anual",
            "linha": 544
          },
          {
            "rotulo": "Próxima revisão (ajuste e limpeza)",
            "tipo": "data",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 545
          },
          {
            "rotulo": "Valor cobrado — revisão ou garantia extra (R$)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 546
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Em dia / Vencida / Cancelada",
            "linha": 547
          },
          {
            "rotulo": "Óculos entregue em",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 548
          },
          {
            "rotulo": "Garantia até",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 549
          },
          {
            "rotulo": "Tipo de garantia",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Defeito de fabricação / Adaptação ao multifocal / Contra quebra ou risco / Tratamento da lente / Só armação",
            "linha": 550
          },
          {
            "rotulo": "Nº da venda ou nota fiscal",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 551
          },
          {
            "rotulo": "Última revisão feita em",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 552
          },
          {
            "rotulo": "Uso da garantia",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Não usou / Ajuste ou peça trocada / Lente trocada / Armação trocada / Refeito — não adaptou / Negada — mau uso",
            "linha": 553
          },
          {
            "rotulo": "Observações",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 554
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 536,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-29",
        "titulo": "Acompanhe seu Óculos · Novo",
        "linha": 558,
        "ancora": "s-29",
        "campos": [
          {
            "rotulo": "Óculos",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 568
          },
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 569
          },
          {
            "rotulo": "Link",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 570
          },
          {
            "rotulo": "Código",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 571
          },
          {
            "rotulo": "Acessos",
            "tipo": "inteiro",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 572
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Ativo / Desativado",
            "linha": 573
          },
          {
            "rotulo": "Etapa mostrada ao cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Pedido feito / Lentes no laboratório / Montagem na loja / Pronto para retirar / Retirado",
            "linha": 574
          },
          {
            "rotulo": "Previsão para retirar",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 575
          },
          {
            "rotulo": "Falta pagar na retirada (R$)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 576
          },
          {
            "rotulo": "Observações",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 577
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 562,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-30",
        "titulo": "Agenda e OS · Novo",
        "linha": 581,
        "ancora": "s-30",
        "campos": [
          {
            "rotulo": "Título / Serviço",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 591
          },
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 592
          },
          {
            "rotulo": "Data e hora",
            "tipo": "data e hora",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 593
          },
          {
            "rotulo": "Endereço do atendimento",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 594
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Agendada / Em execução / Concluída / Cancelada",
            "linha": 595
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 596
          },
          {
            "rotulo": "Observações",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 597
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 585,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-31",
        "titulo": "Clientes · Novo",
        "linha": 601,
        "ancora": "s-31",
        "campos": [
          {
            "rotulo": "Nome / Razão Social",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 611
          },
          {
            "rotulo": "CPF/CNPJ",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 612
          },
          {
            "rotulo": "RG",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 613
          },
          {
            "rotulo": "Inscrição Estadual",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 614
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 615
          },
          {
            "rotulo": "Celular / Telefone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 616
          },
          {
            "rotulo": "E-mail",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 617
          },
          {
            "rotulo": "CEP",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 618
          },
          {
            "rotulo": "Logradouro",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 619
          },
          {
            "rotulo": "Número",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 620
          },
          {
            "rotulo": "Bairro",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 621
          },
          {
            "rotulo": "Cidade",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 622
          },
          {
            "rotulo": "UF",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 623
          },
          {
            "rotulo": "Ativo",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "1 / 0",
            "linha": 624
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 605,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-32",
        "titulo": "Fornecedores · Novo",
        "linha": 628,
        "ancora": "s-32",
        "campos": [
          {
            "rotulo": "Nome / Razão Social",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 638
          },
          {
            "rotulo": "CNPJ/CPF",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 639
          },
          {
            "rotulo": "WhatsApp",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 640
          },
          {
            "rotulo": "Segmento",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 641
          },
          {
            "rotulo": "Cidade",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 642
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 632,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-33",
        "titulo": "Funcionários · Novo",
        "linha": 646,
        "ancora": "s-33",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 656
          },
          {
            "rotulo": "Função",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Óptico / montador de lentes / atendente / recepção / vendedor / motorista / auxiliar / gerente / financeiro / limpeza, entre outras",
            "linha": 657
          },
          {
            "rotulo": "CPF",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 658
          },
          {
            "rotulo": "RG",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 659
          },
          {
            "rotulo": "Telefone",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 660
          },
          {
            "rotulo": "E-mail",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 661
          },
          {
            "rotulo": "CEP",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 662
          },
          {
            "rotulo": "Endereço",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 663
          },
          {
            "rotulo": "Bairro",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 664
          },
          {
            "rotulo": "Cidade",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 665
          },
          {
            "rotulo": "UF",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 666
          },
          {
            "rotulo": "Comissão (%)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 667
          },
          {
            "rotulo": "Ativo",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "1 / 0",
            "linha": 668
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 650,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-34",
        "titulo": "Anexos · Novo",
        "linha": 672,
        "ancora": "s-34",
        "campos": [
          {
            "rotulo": "Arquivo",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 682
          },
          {
            "rotulo": "Caminho / URL",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 683
          },
          {
            "rotulo": "Origem",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Clientes / Agenda e OS / Contas a Receber / Contas a Pagar / Notas Fiscais",
            "linha": 684
          },
          {
            "rotulo": "Seq de origem",
            "tipo": "inteiro",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Identificador do registro relacionado",
            "linha": 685
          },
          {
            "rotulo": "Tipo (MIME)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 686
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 676,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-35",
        "titulo": "Cobrança · Novo",
        "linha": 690,
        "ancora": "s-35",
        "campos": [
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 700
          },
          {
            "rotulo": "Referência",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 701
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 702
          },
          {
            "rotulo": "Meio",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "pix / boleto / cartao",
            "linha": 703
          },
          {
            "rotulo": "Vencimento",
            "tipo": "data",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 704
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Pendente / Pago / Cancelado",
            "linha": 705
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 694,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-36",
        "titulo": "Contas a Receber · Novo",
        "linha": 709,
        "ancora": "s-36",
        "campos": [
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 719
          },
          {
            "rotulo": "Descrição",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 720
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 721
          },
          {
            "rotulo": "Vencimento",
            "tipo": "data",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 722
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Aberto / Recebido / Cancelado",
            "linha": 723
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 713,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-37",
        "titulo": "Contas a Pagar · Novo",
        "linha": 727,
        "ancora": "s-37",
        "campos": [
          {
            "rotulo": "Fornecedor",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de fornecedores",
            "linha": 737
          },
          {
            "rotulo": "Descrição",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 738
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 739
          },
          {
            "rotulo": "Vencimento",
            "tipo": "data",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 740
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Aberto / Pago / Cancelado",
            "linha": 741
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 731,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-38",
        "titulo": "Controle de Caixa · Novo",
        "linha": 745,
        "ancora": "s-38",
        "campos": [
          {
            "rotulo": "Data",
            "tipo": "data",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 755
          },
          {
            "rotulo": "Tipo",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Entrada / Saída / Sangria",
            "linha": 756
          },
          {
            "rotulo": "Descrição",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 757
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 758
          },
          {
            "rotulo": "Cliente (entrada)",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 759
          },
          {
            "rotulo": "Fornecedor (saída)",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 760
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 749,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-39",
        "titulo": "Notas Fiscais · Novo",
        "linha": 764,
        "ancora": "s-39",
        "campos": [
          {
            "rotulo": "Cliente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Cadastro de clientes",
            "linha": 774
          },
          {
            "rotulo": "Tipo",
            "tipo": "seleção",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "nfse / nfe / nfce / fatura",
            "linha": 775
          },
          {
            "rotulo": "Número",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 776
          },
          {
            "rotulo": "Valor (R$)",
            "tipo": "decimal",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 777
          },
          {
            "rotulo": "Status",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Pendente / emitida / Cancelada / erro",
            "linha": 778
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 768,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-40",
        "titulo": "Usuários · Novo",
        "linha": 782,
        "ancora": "s-40",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 792
          },
          {
            "rotulo": "Login",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 793
          },
          {
            "rotulo": "Senha",
            "tipo": "senha",
            "obrigatorio": "Não indicada",
            "formato": "Vazio mantém a existente",
            "linha": 794
          },
          {
            "rotulo": "E-mail",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 795
          },
          {
            "rotulo": "Papel de acesso",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Dono / gerente / financeiro / operador",
            "linha": 796
          },
          {
            "rotulo": "Ativo",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "1 / 0",
            "linha": 797
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 786,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-41",
        "titulo": "Configurações · Novo",
        "linha": 801,
        "ancora": "s-41",
        "campos": [
          {
            "rotulo": "Variável",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 811
          },
          {
            "rotulo": "Valor",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 812
          },
          {
            "rotulo": "Descrição",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 813
          }
        ],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 805,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-42",
        "titulo": "Fechamento Mensal · Documentos",
        "linha": 817,
        "ancora": "s-42",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "controle de mês",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 827
          }
        ],
        "acoes": [
          "Arquivo",
          "Importar pasta",
          "Excluir tudo do mês"
        ],
        "colunas": [
          "Arquivo",
          "Status",
          "Fornecedor",
          "Classe",
          "Data",
          "Valor",
          "OK",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 821,
        "acoesLinha": 823,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-43",
        "titulo": "Fechamento Mensal · Lançamentos",
        "linha": 831,
        "ancora": "s-43",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "controle de mês",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 839
          }
        ],
        "acoes": [
          "+ Novo lançamento"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 835,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-44",
        "titulo": "Fechamento Mensal · Contas",
        "linha": 843,
        "ancora": "s-44",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "controle de mês",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 853
          }
        ],
        "acoes": [
          "+ Nova conta"
        ],
        "colunas": [
          "Conta",
          "Tipo",
          "Banco",
          "Agência/número",
          "Saldo inicial",
          "Saldo atual",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 847,
        "acoesLinha": 849,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-45",
        "titulo": "Fechamento Mensal · Planilhas",
        "linha": 857,
        "ancora": "s-45",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "controle de mês",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 867
          }
        ],
        "acoes": [
          "Gerar planilha"
        ],
        "colunas": [
          "Mês",
          "Status",
          "E-mail do contador",
          "Ações"
        ],
        "secoes": [],
        "capturas": [],
        "colunasLinha": 861,
        "acoesLinha": 863,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-46",
        "titulo": "Fechamento Mensal · Config",
        "linha": 871,
        "ancora": "s-46",
        "campos": [
          {
            "rotulo": "ID/Sigla da empresa",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 879
          },
          {
            "rotulo": "Empresa",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 880
          },
          {
            "rotulo": "CNPJ",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 881
          },
          {
            "rotulo": "Nome do contador",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 882
          },
          {
            "rotulo": "E-mail do contador",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 883
          }
        ],
        "acoes": [
          "+ regra",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 875,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-47",
        "titulo": "Receitas e Armações · Editar",
        "linha": 887,
        "ancora": "s-47",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 891,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-48",
        "titulo": "Pedidos no Laboratório · Editar",
        "linha": 897,
        "ancora": "s-48",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 901,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-49",
        "titulo": "Garantia e Revisão · Editar",
        "linha": 907,
        "ancora": "s-49",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 911,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-50",
        "titulo": "Acompanhe seu Óculos · Editar",
        "linha": 917,
        "ancora": "s-50",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 921,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-51",
        "titulo": "Agenda e OS · Editar",
        "linha": 927,
        "ancora": "s-51",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 931,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-52",
        "titulo": "Notas Fiscais · Configuração Fiscal — NFS-e Nacional",
        "linha": 937,
        "ancora": "s-52",
        "campos": [
          {
            "rotulo": "Modo de emissão",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 947
          },
          {
            "rotulo": "Ambiente",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Homologação ou produção",
            "linha": 948
          },
          {
            "rotulo": "Regime",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 949
          },
          {
            "rotulo": "CNPJ do emitente",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 950
          },
          {
            "rotulo": "Razão social",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 951
          },
          {
            "rotulo": "Inscrição Municipal",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 952
          },
          {
            "rotulo": "Município (código IBGE)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 953
          },
          {
            "rotulo": "Item da lista (LC 116)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 954
          },
          {
            "rotulo": "Código nacional do serviço",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "6 dígitos, automático pelo item",
            "linha": 955
          },
          {
            "rotulo": "Alíquota ISS (%)",
            "tipo": "decimal",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 956
          },
          {
            "rotulo": "Gateway — URL base",
            "tipo": "URL",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 957
          },
          {
            "rotulo": "Gateway — token",
            "tipo": "senha",
            "obrigatorio": "Não indicada",
            "formato": "Vazio mantém o existente",
            "linha": 958
          },
          {
            "rotulo": "E-mail do contador",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 959
          },
          {
            "rotulo": "E-mail remetente (respostas)",
            "tipo": "texto",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 960
          },
          {
            "rotulo": "Enviar NFS-e ao cliente por e-mail",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 961
          },
          {
            "rotulo": "Enviar ao contador todo mês",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 962
          },
          {
            "rotulo": "Certificado .pfx (A1)",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 963
          },
          {
            "rotulo": "Senha do certificado",
            "tipo": "senha",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 964
          }
        ],
        "acoes": [
          "Enviar certificado",
          "Mostrar senha",
          "Abrir Emissor Público para MEI",
          "Cancelar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 941,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-53",
        "titulo": "Configurações · Módulos do menu",
        "linha": 968,
        "ancora": "s-53",
        "campos": [
          {
            "rotulo": "Alvo",
            "tipo": "combobox",
            "obrigatorio": "Não indicada",
            "formato": "Geral (todos) ou usuário específico",
            "linha": 978
          },
          {
            "rotulo": "Módulos ópticos",
            "tipo": "checkbox por módulo",
            "obrigatorio": "Não indicada",
            "formato": "Preço da Lente, Receitas e Armações, Pedidos no Laboratório, Garantia e Revisão, Acompanhe seu Óculos",
            "linha": 979
          },
          {
            "rotulo": "Módulos operacionais",
            "tipo": "checkbox por módulo",
            "obrigatorio": "Não indicada",
            "formato": "Agenda e OS, Clientes, Fornecedores, Funcionários, Anexos, Mapas e Rotas, Otimização de Rotas",
            "linha": 980
          },
          {
            "rotulo": "Módulos financeiros e administrativos",
            "tipo": "checkbox por módulo",
            "obrigatorio": "Não indicada",
            "formato": "Fechamento Mensal, Cobrança, Contas a Receber, Contas a Pagar, Controle de Caixa, Notas Fiscais, Nota de Produto, Relatórios, Usuários, Suporte, Meus Dados",
            "linha": 981
          }
        ],
        "acoes": [
          "Fechar",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 972,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-54",
        "titulo": "Configurações · E-mail próprio",
        "linha": 985,
        "ancora": "s-54",
        "campos": [],
        "acoes": [
          "Cancelar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 989,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-55",
        "titulo": "Contas a Receber · Régua de cobrança (Pix)",
        "linha": 995,
        "ancora": "s-55",
        "campos": [
          {
            "rotulo": "Régua desligada",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "Estado inicial exibido",
            "linha": 1007
          }
        ],
        "acoes": [
          "Fechar",
          "Rodar agora"
        ],
        "colunas": [],
        "secoes": [
          "Régua de cobrança automática",
          "Fila de WhatsApp"
        ],
        "capturas": [],
        "secoesLinha": 999,
        "acoesLinha": 1001,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-56",
        "titulo": "Suporte",
        "linha": 1011,
        "ancora": "s-56",
        "campos": [
          {
            "rotulo": "Buscar…",
            "tipo": "busca",
            "obrigatorio": "Opcional para a consulta",
            "formato": "Chamados",
            "linha": 1021
          }
        ],
        "acoes": [
          "Tutorial (PDF)",
          "+ Novo chamado",
          "Abrir conversa"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1015,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-57",
        "titulo": "Suporte · Novo chamado",
        "linha": 1025,
        "ancora": "s-57",
        "campos": [
          {
            "rotulo": "Assunto",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 1035
          },
          {
            "rotulo": "Descreva o que está acontecendo",
            "tipo": "texto longo",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 1036
          },
          {
            "rotulo": "Anexar imagens ou documentos PDF",
            "tipo": "arquivo",
            "obrigatorio": "Não indicada",
            "formato": "Até 5 arquivos, imagem até 2 MB, PDF até 5 MB",
            "linha": 1037
          }
        ],
        "acoes": [
          "Colar/anexar arquivo",
          "Enviar e receber a resposta",
          "Fechar"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1029,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Configuração e operação fiscal",
        "linha": 1043,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "NF-e de mercadoria modelo 55 em homologação e emissão com certificado A1 no ambiente apropriado. NFS-e depende de parâmetros da empresa e do município.",
          "[Produto e perguntas frequentes](https://oticas.fragasoft.com.br/#faq)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "QR, link e avisos",
        "linha": 1044,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "A lista mostra o link e a etapa. O fornecedor descreve cadastro do link de acompanhamento e contato com o cliente pelo pedido.",
          "[Produto](https://oticas.fragasoft.com.br/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Agenda e OS · fotos e assinatura",
        "linha": 1045,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "A lista oferece fotos e geração da OS. O fornecedor descreve impressão com foto e assinatura.",
          "[Produto](https://oticas.fragasoft.com.br/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Pix, e-mail e menu",
        "linha": 1046,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Variáveis de cobrança alimentam Pix e lembretes. Configuração do menu permite limitar a loja ou o operador, segundo o fornecedor.",
          "[Produto e perguntas frequentes](https://oticas.fragasoft.com.br/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Suporte e configurações auxiliares",
        "linha": 1047,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "O envio ao contador foi identificado. Suporte, Config. Fiscal, Régua Pix, E-mail próprio e Menu de módulos constam individualmente entre as telas visitadas.",
          "Interface e [produto](https://oticas.fragasoft.com.br/)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "A demonstração mostra inclusão, edição e exclusão em módulos selecionados. A persistência, as validações no servidor e as confirmações de exclusão não foram exercitadas.",
        "linha": 1069
      },
      {
        "texto": "Foi possível inspecionar os controles de impressão, comunicação e emissão. O envio real, a emissão fiscal e a cobrança não foram acionados.",
        "linha": 1070
      },
      {
        "texto": "Foram cotejados os formulários Novo e Editar dos cinco módulos ópticos indicados. As demais edições, configurações auxiliares, envio de anexo, relatórios gerados e níveis de permissão de uma conta contratada ainda exigem conferência.",
        "linha": 1071
      },
      {
        "texto": "A oferta oficial descreve a operação sem estoque e PDV nativos. Uma listagem de variantes de armação em estoque ou um checkout próprio não apareceu no menu observado.",
        "linha": 1072
      }
    ],
    "complementos": [
      {
        "secao": "Referências visuais oficiais",
        "texto": "## Referências visuais oficiais",
        "linha": 1049
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Preço da Lente](https://oticas.fragasoft.com.br/_s/img/tela-pc_01-vitrine-1190.af9b1cf911.webp)",
        "linha": 1051
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Receitas e Armações](https://oticas.fragasoft.com.br/_s/img/tela-pc_02-n_receitas-1190.95f1e442c8.webp)",
        "linha": 1052
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Pedidos no Laboratório](https://oticas.fragasoft.com.br/_s/img/tela-pc_03-n_laboratorio-1190.1b71cbe675.webp)",
        "linha": 1053
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Agenda e OS](https://oticas.fragasoft.com.br/_s/img/tela-pc_06-agenda-1190.11aca510eb.webp)",
        "linha": 1054
      },
      {
        "secao": "Referências visuais oficiais",
        "texto": "- [Relatórios](https://oticas.fragasoft.com.br/_s/img/tela-pc_19-relatorios-1190.4b85f7ee54.webp)",
        "linha": 1055
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 1057
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Cliente → receita → orçamento.** O formulário de receita seleciona um cliente do cadastro e conserva armação, grau OD/OE e medidas como textos. A calculadora recebe grau, lente, tratamento, custos e markup próprios. A validade vem de Configurações. O fornecedor descreve PDF com especificação e valor final, enquanto o painel de cálculo mostra a margem. Na simulação, trocar visão simples sem tratamento por multifocal com antirreflexo e fotossensível elevou o orçamento de R$ 826,50 para R$ 1.551,92, com a parcela da armação mantida em R$ 608,00. A transferência automática da receita para o simulador ficou pendente.",
        "linha": 1059
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Pedido ao laboratório → revisão → retirada.** O pedido reúne identificador do laboratório, custos, montagem e previsão. O andamento técnico tem opções próprias, inclusive retorno para refazer. Garantia mantém revisão e referência da venda. Acompanha seu Óculos guarda código, previsão, etapa e valor restante. O cliente é a ligação observada. A propagação automática entre módulos ficou sem confirmação.",
        "linha": 1061
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Agenda/OS → fotos, rotas e documentos.** A OS combina cliente, endereço, horário e status. Fotos e impressão aparecem na linha. O planejador usa endereços da agenda, data e origem para preparar as paradas. A emissão de NFS-e aparece em algumas linhas e depende de parametrização fiscal.",
        "linha": 1063
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Contas → Pix → caixa → fechamento.** Contas a receber associam cliente, vencimento, valor e situação. A chave Pix e a régua são configuráveis. Caixa separa entrada, saída e sangria e distingue cliente e fornecedor por tipo. Fechamento reúne competência, documentos, contas, lançamentos e planilha do contador. Perfil e configuração restringem as ações disponíveis.",
        "linha": 1065
      }
    ]
  },
  {
    "id": "linceia",
    "nome": "LinceIA",
    "fonte": "Sistemas/Analises/oticas/linceia/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Teste o LinceIA grátis",
        "linha": 18,
        "ancora": "p-01",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Solicitado para criar a conta",
            "formato": "Exemplo exibido de endereço de e-mail",
            "linha": 28
          },
          {
            "rotulo": "Crie uma senha",
            "tipo": "password",
            "obrigatorio": "Solicitado para criar a conta",
            "formato": "Pelo menos 8 caracteres",
            "linha": 29
          },
          {
            "rotulo": "Mostrar senha",
            "tipo": "alternância",
            "obrigatorio": "Opcional",
            "formato": "Desativada inicialmente",
            "linha": 30
          }
        ],
        "acoes": [
          "Criar minha conta",
          "Mostrar senha",
          "Entrar",
          "Fale com a gente",
          "Termos de Uso",
          "Política de Privacidade"
        ],
        "colunas": [],
        "secoes": [
          "Cadastro"
        ],
        "capturas": [
          "capturas/P-01.jpg"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Entre na sua conta",
        "linha": 36,
        "ancora": "p-02",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Solicitado para entrar",
            "formato": "E-mail da conta",
            "linha": 46
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Solicitado para entrar",
            "formato": "Senha da conta",
            "linha": 47
          },
          {
            "rotulo": "Mostrar senha",
            "tipo": "alternância",
            "obrigatorio": "Opcional",
            "formato": "Exibe ou oculta o conteúdo digitado",
            "linha": 48
          }
        ],
        "acoes": [
          "Entrar",
          "Mostrar senha",
          "Esqueci minha senha",
          "Criar conta"
        ],
        "colunas": [],
        "secoes": [
          "Acesso"
        ],
        "capturas": [
          "capturas/P-02.jpg"
        ],
        "secoesLinha": 40,
        "acoesLinha": 42,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-03",
        "titulo": "Esqueci minha senha",
        "linha": 54,
        "ancora": "p-03",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Solicitado para enviar",
            "formato": "E-mail da conta",
            "linha": 64
          }
        ],
        "acoes": [
          "Enviar link",
          "Entrar"
        ],
        "colunas": [],
        "secoes": [
          "Recuperação de acesso"
        ],
        "capturas": [
          "capturas/P-03.jpg"
        ],
        "secoesLinha": 58,
        "acoesLinha": 60,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-04",
        "titulo": "Central de ajuda",
        "linha": 70,
        "ancora": "p-04",
        "campos": [],
        "acoes": [
          "Abrir artigo",
          "Ir para funcionalidades",
          "Abrir cadastro"
        ],
        "colunas": [],
        "secoes": [
          "Primeiros passos",
          "Clientes e receitas",
          "Ordens de serviço",
          "Produtos e estoque",
          "Vendas e caixa",
          "Financeiro",
          "Conta e equipe"
        ],
        "capturas": [
          "capturas/P-04.jpg"
        ],
        "secoesLinha": 74,
        "acoesLinha": 76,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-05",
        "titulo": "Preço do LinceIA",
        "linha": 84,
        "ancora": "p-05",
        "campos": [],
        "acoes": [
          "Testar 14 dias grátis"
        ],
        "colunas": [],
        "secoes": [
          "Plano LinceIA",
          "Condições e recursos do plano"
        ],
        "capturas": [
          "capturas/P-05.jpg"
        ],
        "secoesLinha": 88,
        "acoesLinha": 90,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-06",
        "titulo": "Apresentação e exemplos",
        "linha": 98,
        "ancora": "p-06",
        "campos": [],
        "acoes": [
          "Explorar exemplos",
          "Reproduzir demonstração",
          "Testar 14 dias grátis"
        ],
        "colunas": [],
        "secoes": [
          "CRM",
          "Relacionamento",
          "Inteligência artificial",
          "Vendas e gestão"
        ],
        "capturas": [
          "capturas/P-06.jpg"
        ],
        "secoesLinha": 102,
        "acoesLinha": 104,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-07",
        "titulo": "E-mail confirmado",
        "linha": 112,
        "ancora": "p-07",
        "campos": [],
        "acoes": [
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Confirmação de e-mail concluída"
        ],
        "capturas": [
          "capturas/P-07.jpg"
        ],
        "secoesLinha": 116,
        "acoesLinha": 118,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Sua ótica · Etapa 1",
        "linha": 230,
        "ancora": "s-01",
        "campos": [
          {
            "rotulo": "Nome da ótica",
            "tipo": "texto",
            "obrigatorio": "Obrigatório",
            "formato": "Define o nome e endereço da ótica",
            "linha": 240
          },
          {
            "rotulo": "Seu nome",
            "tipo": "texto",
            "obrigatorio": "Obrigatório",
            "formato": "Nome da pessoa",
            "linha": 241
          },
          {
            "rotulo": "WhatsApp da loja (opcional)",
            "tipo": "telefone",
            "obrigatorio": "Opcional",
            "formato": "Pode preencher depois",
            "linha": 242
          },
          {
            "rotulo": "CEP da loja (opcional)",
            "tipo": "texto",
            "obrigatorio": "Opcional",
            "formato": "Sugere endereço",
            "linha": 243
          }
        ],
        "acoes": [
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Passo 1 de 2"
        ],
        "capturas": [
          "capturas/S-01.jpg"
        ],
        "secoesLinha": 234,
        "acoesLinha": 236,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "Como é a sua ótica? · Etapa 2",
        "linha": 249,
        "ancora": "s-02",
        "campos": [
          {
            "rotulo": "O que faz parte do dia a dia?",
            "tipo": "seleção múltipla",
            "obrigatorio": "A confirmar",
            "formato": "Óculos de grau sob encomenda · Exame de vista na loja · Venda no crediário, carnê ou cheque",
            "linha": 259
          },
          {
            "rotulo": "Quem trabalha na ótica?",
            "tipo": "seleção única",
            "obrigatorio": "Necessário para concluir",
            "formato": "Só eu · Eu e minha equipe",
            "linha": 260
          },
          {
            "rotulo": "Por onde você quer começar?",
            "tipo": "seleção única",
            "obrigatorio": "Opcional",
            "formato": "Controlar o estoque · Controlar o dinheiro · Trazer clientes de volta",
            "linha": 261
          }
        ],
        "acoes": [
          "Concluir",
          "Voltar",
          "Pular"
        ],
        "colunas": [],
        "secoes": [
          "Passo 2 de 2"
        ],
        "capturas": [
          "capturas/S-02.jpg"
        ],
        "secoesLinha": 253,
        "acoesLinha": 255,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Painel inicial após a confirmação",
        "linha": 267,
        "ancora": "s-03",
        "campos": [],
        "acoes": [
          "Ajuda sobre esta tela",
          "Abrir minha primeira OS",
          "Nova venda",
          "Explorar a Ótica Exemplo",
          "Ocultar primeiros passos",
          "Conectar WhatsApp",
          "Ver o passo a passo na central de ajuda",
          "Personalizar",
          "Estoque Quanto há de cada produto, por loja",
          "Entrada de mercadoria As compras dos fornecedores entrando no estoque",
          "Inventário Conte o estoque e veja as diferenças",
          "Nova venda Venda de balcão: produtos e forma de pagamento",
          "Nova OS O pedido de óculos, com a receita, a lente e a armação",
          "Agenda Os exames e atendimentos marcados na loja",
          "Estoque Baixo",
          "Aniversariantes da Semana",
          "Parado há 180+ dias",
          "Vendas da Semana",
          "Estoque Baixo (3 produtos)",
          "Lente CR-39 1.56 antirreflexo",
          "Ray-Ban RB5154 Preto 51-21",
          "Estojo rígido com flanela",
          "Produtos mais vendidos do mês",
          "Lente multifocal digital 1.67",
          "Armação Oakley Holbrook",
          "Lente visão simples 1.56 AR",
          "Óculos de sol Ray-Ban Aviador"
        ],
        "colunas": [
          "Produto",
          "Atual",
          "Mín.",
          "Total"
        ],
        "secoes": [
          "Painel",
          "Primeiros passos",
          "Configure sua loja",
          "Conecte o WhatsApp da loja",
          "Seus atalhos",
          "Vendas do Mês",
          "Estoque Baixo",
          "Aniversariantes da Semana",
          "Recuperados nos últimos 90 dias",
          "Parado há 180+ dias",
          "Vendas da Semana",
          "Estoque Baixo (3 produtos)",
          "Produtos mais vendidos do mês"
        ],
        "capturas": [
          "capturas/S-03.jpg"
        ],
        "secoesLinha": 271,
        "acoesLinha": 273,
        "colunasLinha": 275,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-04",
        "titulo": "Vendas",
        "linha": 283,
        "ancora": "s-04",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · No. da venda ou nome do cliente",
            "linha": 293
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 294
          },
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 295
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 296
          }
        ],
        "acoes": [
          "Todas",
          "Minhas vendas",
          "Ajuda sobre esta tela",
          "Nova venda",
          "Todos",
          "Período",
          "30/11/2026 - 06/12/2026",
          "Todas as lojas"
        ],
        "colunas": [],
        "secoes": [
          "Venda",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-04.jpg"
        ],
        "secoesLinha": 287,
        "acoesLinha": 289,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-05",
        "titulo": "Ordens de Serviço",
        "linha": 302,
        "ancora": "s-05",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · No. da OS ou nome do cliente",
            "linha": 312
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 313
          },
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 314
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 315
          },
          {
            "rotulo": "Só as atrasadas no laboratório (previsão do laboratório depois da data prometida)",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 316
          }
        ],
        "acoes": [
          "Lista",
          "Etapas",
          "Prazos",
          "Ajuda sobre esta tela",
          "Nova ordem de serviço",
          "Ótica Demonstração Tonni",
          "Ativos",
          "Período",
          "30/11/2026 - 06/12/2026",
          "Todos"
        ],
        "colunas": [],
        "secoes": [
          "Ordens de Serviço",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-05.jpg"
        ],
        "secoesLinha": 306,
        "acoesLinha": 308,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-06",
        "titulo": "PDV",
        "linha": 322,
        "ancora": "s-06",
        "campos": [
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 332
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Abrir caixa",
          "Ótica Demonstração Tonni",
          "1 de dezembro de 2026"
        ],
        "colunas": [],
        "secoes": [
          "PDV - Ponto de Venda"
        ],
        "capturas": [
          "capturas/S-06.jpg"
        ],
        "secoesLinha": 326,
        "acoesLinha": 328,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-07",
        "titulo": "Clientes",
        "linha": 338,
        "ancora": "s-07",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, CPF/CNPJ, RG ou e-mail",
            "linha": 348
          },
          {
            "rotulo": "Tipo de Cliente",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 349
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Importar Clientes",
          "Importar Receitas",
          "Importar Histórico",
          "Novo cliente",
          "Card view",
          "Table view",
          "Todos os Tipos"
        ],
        "colunas": [],
        "secoes": [
          "Clientes",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-07.jpg"
        ],
        "secoesLinha": 342,
        "acoesLinha": 344,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-08",
        "titulo": "Agenda",
        "linha": 355,
        "ancora": "s-08",
        "campos": [
          {
            "rotulo": "Profissional",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 365
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 366
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Novo agendamento",
          "Anterior",
          "Hoje",
          "Próximo",
          "dezembro 2026",
          "Dia",
          "Semana",
          "Todos os profissionais",
          "Todos os status",
          "Disponibilidade",
          "Hoje: nenhum atendimento"
        ],
        "colunas": [],
        "secoes": [
          "Agenda"
        ],
        "capturas": [
          "capturas/S-08.jpg"
        ],
        "secoesLinha": 359,
        "acoesLinha": 361,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-09",
        "titulo": "Conversas",
        "linha": 372,
        "ancora": "s-09",
        "campos": [],
        "acoes": [
          "Conversas",
          "Atendente automático",
          "Ajuda sobre esta tela",
          "Respostas prontas",
          "Conectar o WhatsApp da loja",
          "Ver como fica no exemplo",
          "Ver o passo a passo na central de ajuda"
        ],
        "colunas": [],
        "secoes": [
          "Conversas",
          "Todas as conversas do WhatsApp da loja, num lugar só"
        ],
        "capturas": [
          "capturas/S-09.jpg"
        ],
        "secoesLinha": 376,
        "acoesLinha": 378,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-10",
        "titulo": "Produtos",
        "linha": 384,
        "ancora": "s-10",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, descrição ou SKU",
            "linha": 394
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 395
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 396
          },
          {
            "rotulo": "Dados fiscais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 397
          },
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 398
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Estoque",
          "Reajustar preços",
          "Definir NCM",
          "Importar Produtos",
          "Novo Produto",
          "Card view",
          "Table view",
          "Todas",
          "Todos",
          "Ativos"
        ],
        "colunas": [],
        "secoes": [
          "Produtos",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-10.jpg"
        ],
        "secoesLinha": 388,
        "acoesLinha": 390,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-11",
        "titulo": "Estoque",
        "linha": 404,
        "ancora": "s-11",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, SKU ou código de barras",
            "linha": 414
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 415
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 416
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 417
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 418
          },
          {
            "rotulo": "Abaixo do mínimo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 419
          },
          {
            "rotulo": "Sem giro há 90 dias",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 420
          }
        ],
        "acoes": [
          "Posição",
          "Inventário",
          "Ajuda sobre esta tela",
          "Todas",
          "Selecione"
        ],
        "colunas": [],
        "secoes": [
          "Estoque",
          "Filtros"
        ],
        "capturas": [
          "capturas/S-11.jpg"
        ],
        "secoesLinha": 408,
        "acoesLinha": 410,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-12",
        "titulo": "Compras",
        "linha": 426,
        "ancora": "s-12",
        "campos": [],
        "acoes": [
          "Entrada de mercadoria",
          "Fornecedores",
          "Ajuda sobre esta tela",
          "Nova entrada"
        ],
        "colunas": [],
        "secoes": [
          "Entrada de mercadoria"
        ],
        "capturas": [
          "capturas/S-12.jpg"
        ],
        "secoesLinha": 430,
        "acoesLinha": 432,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-13",
        "titulo": "Contas a Receber",
        "linha": 438,
        "ancora": "s-13",
        "campos": [
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 448
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 449
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Título avulso",
          "Todas",
          "Ótica Demonstração Tonni",
          "Qualquer data"
        ],
        "colunas": [],
        "secoes": [
          "Contas a Receber",
          "Títulos"
        ],
        "capturas": [
          "capturas/S-13.jpg"
        ],
        "secoesLinha": 442,
        "acoesLinha": 444,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-14",
        "titulo": "Contas a Pagar",
        "linha": 455,
        "ancora": "s-14",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Descrição",
            "linha": 465
          },
          {
            "rotulo": "Status de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 466
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 467
          },
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 468
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Nova Conta a Pagar",
          "Todas",
          "Ótica Demonstração Tonni",
          "Período",
          "Todas as datas"
        ],
        "colunas": [],
        "secoes": [
          "Contas a Pagar",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-14.jpg"
        ],
        "secoesLinha": 459,
        "acoesLinha": 461,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-15",
        "titulo": "Conciliação",
        "linha": 474,
        "ancora": "s-15",
        "campos": [
          {
            "rotulo": "Conta",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 484
          },
          {
            "rotulo": "Extrato x sistema Auditoria de taxas",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Extrato x sistema, Auditoria de taxas",
            "linha": 485
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Escolha a conta",
          "01/11/2026",
          "30/11/2026",
          "Importar OFX",
          "Importar planilha",
          "Extrato x sistema",
          "Auditoria de taxas"
        ],
        "colunas": [],
        "secoes": [
          "Conciliação"
        ],
        "capturas": [
          "capturas/S-15.jpg"
        ],
        "secoesLinha": 478,
        "acoesLinha": 480,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-16",
        "titulo": "Notas fiscais",
        "linha": 491,
        "ancora": "s-16",
        "campos": [
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 501
          },
          {
            "rotulo": "Mês",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 502
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 503
          },
          {
            "rotulo": "Mês de emissão",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 504
          },
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 505
          },
          {
            "rotulo": "Modelo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 506
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Ótica Demonstração Tonni",
          "Novembro de 2026",
          "Baixar XMLs (.zip)",
          "Resumo PDF",
          "Resumo CSV",
          "Lojas → Dados fiscais",
          "Todas as lojas",
          "Todos os meses",
          "Todas",
          "NFC-e e NF-e"
        ],
        "colunas": [],
        "secoes": [
          "Notas fiscais",
          "Para o contador"
        ],
        "capturas": [
          "capturas/S-16.jpg"
        ],
        "secoesLinha": 495,
        "acoesLinha": 497,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-17",
        "titulo": "Relatórios",
        "linha": 512,
        "ancora": "s-17",
        "campos": [
          {
            "rotulo": "Agrupar por",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 522
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 523
          },
          {
            "rotulo": "Atraso histórico",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 524
          }
        ],
        "acoes": [
          "Fluxo de caixa",
          "DRE",
          "Giro de estoque",
          "Pessoas",
          "Ajuda sobre esta tela",
          "Exportar",
          "01/12/2026",
          "31/01/2027",
          "Semanal",
          "Ótica Demonstração Tonni",
          "Definir"
        ],
        "colunas": [],
        "secoes": [
          "Fluxo de caixa"
        ],
        "capturas": [
          "capturas/S-17.jpg"
        ],
        "secoesLinha": 516,
        "acoesLinha": 518,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-18",
        "titulo": "Retornos",
        "linha": 530,
        "ancora": "s-18",
        "campos": [
          {
            "rotulo": "Vencendo em",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 540
          },
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 541
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 542
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 543
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Mensagem",
          "Próximos 60 dias",
          "Todas",
          "Ótica Demonstração Tonni",
          "Qualquer data",
          "Todos"
        ],
        "colunas": [],
        "secoes": [
          "Retornos",
          "Clientes para contatar"
        ],
        "capturas": [
          "capturas/S-18.jpg"
        ],
        "secoesLinha": 534,
        "acoesLinha": 536,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-19",
        "titulo": "Metas e ranking",
        "linha": 549,
        "ancora": "s-19",
        "campos": [],
        "acoes": [
          "Metas",
          "Ranking de vendas",
          "Ajuda sobre esta tela",
          "Mês anterior",
          "Próximo mês",
          "Copiar mês anterior",
          "Nova meta"
        ],
        "colunas": [],
        "secoes": [
          "Metas",
          "Metas do mês"
        ],
        "capturas": [
          "capturas/S-19.jpg"
        ],
        "secoesLinha": 553,
        "acoesLinha": 555,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-20",
        "titulo": "Comissões",
        "linha": 561,
        "ancora": "s-20",
        "campos": [],
        "acoes": [
          "Fechamento",
          "Regras",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Fechamento de comissões",
          "Meses",
          "—"
        ],
        "capturas": [
          "capturas/S-20.jpg"
        ],
        "secoesLinha": 565,
        "acoesLinha": 567,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-21",
        "titulo": "Folha",
        "linha": 573,
        "ancora": "s-21",
        "campos": [
          {
            "rotulo": "Ano",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 583
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 584
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 585
          }
        ],
        "acoes": [
          "Folha de pagamento",
          "Colaboradores",
          "Ajuda sobre esta tela",
          "Feriados",
          "Nova folha",
          "Ano",
          "Loja",
          "Tipo"
        ],
        "colunas": [],
        "secoes": [
          "Folha de pagamento"
        ],
        "capturas": [
          "capturas/S-21.jpg"
        ],
        "secoesLinha": 577,
        "acoesLinha": 579,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-22",
        "titulo": "Configurações",
        "linha": 591,
        "ancora": "s-22",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Editar",
          "Excluir"
        ],
        "colunas": [],
        "secoes": [
          "Lojas",
          "Ótica Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-22.jpg"
        ],
        "secoesLinha": 595,
        "acoesLinha": 597,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-23",
        "titulo": "Minhas vendas",
        "linha": 603,
        "ancora": "s-23",
        "campos": [],
        "acoes": [
          "Todas",
          "Minhas vendas",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Minhas vendas",
          "Vendas",
          "Posição no ranking",
          "Comissão do mês"
        ],
        "capturas": [
          "capturas/S-23.jpg"
        ],
        "secoesLinha": 607,
        "acoesLinha": 609,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-24",
        "titulo": "Nova venda",
        "linha": 615,
        "ancora": "s-24",
        "campos": [
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 625
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 626
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 627
          },
          {
            "rotulo": "Ordem de serviço",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 628
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 629
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 630
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 631
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 632
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 633
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · R$ 0,00",
            "linha": 634
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta venda...",
            "linha": 635
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Ótica Demonstração Tonni",
          "Pessoa Demo Tonni",
          "Dividir com outro vendedor",
          "Selecione uma ordem de serviço",
          "Selecione um cliente...",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Selecionar tipo",
          "Adicionar Pagamento",
          "Selecionar cliente"
        ],
        "colunas": [],
        "secoes": [
          "Venda",
          "Detalhes",
          "Adicionar produtos e serviços",
          "Pagamentos",
          "Observações",
          "Resumo do Pedido"
        ],
        "capturas": [
          "capturas/S-24.jpg"
        ],
        "secoesLinha": 619,
        "acoesLinha": 621,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-25",
        "titulo": "Etapas",
        "linha": 641,
        "ancora": "s-25",
        "campos": [
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 651
          }
        ],
        "acoes": [
          "Lista",
          "Etapas",
          "Prazos",
          "Ajuda sobre esta tela",
          "Ótica Demonstração Tonni"
        ],
        "colunas": [],
        "secoes": [
          "Gerir etapas",
          "Filtros",
          "Inicial",
          "Serviço encaminhado",
          "Retorno do laboratório",
          "Concluído",
          "Cancelado"
        ],
        "capturas": [
          "capturas/S-25.jpg"
        ],
        "secoesLinha": 645,
        "acoesLinha": 647,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-26",
        "titulo": "Prazos",
        "linha": 657,
        "ancora": "s-26",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 667
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 668
          }
        ],
        "acoes": [
          "Lista",
          "Etapas",
          "Prazos",
          "Ajuda sobre esta tela",
          "Período",
          "01/12/2026 - 31/12/2026",
          "Todas"
        ],
        "colunas": [],
        "secoes": [
          "Prazos das OS",
          "Filtros"
        ],
        "capturas": [
          "capturas/S-26.jpg"
        ],
        "secoesLinha": 661,
        "acoesLinha": 663,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-27",
        "titulo": "Atendente automático",
        "linha": 674,
        "ancora": "s-27",
        "campos": [],
        "acoes": [
          "Conversas",
          "Atendente automático",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Atendente automático"
        ],
        "capturas": [
          "capturas/S-27.jpg"
        ],
        "secoesLinha": 678,
        "acoesLinha": 680,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-28",
        "titulo": "Novo Produto",
        "linha": 686,
        "ancora": "s-28",
        "campos": [
          {
            "rotulo": "Nome do Produto *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: Óculos Ray-Ban Aviator",
            "linha": 696
          },
          {
            "rotulo": "SKU *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: RB3025",
            "linha": 697
          },
          {
            "rotulo": "Código de barras (GTIN/EAN)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · SEM GTIN · Limite 14 caracteres",
            "linha": 698
          },
          {
            "rotulo": "Controlar estoque",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 699
          },
          {
            "rotulo": "Descrição",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Informações Gerais, Dados fiscais, Preços e Estoque por Loja",
            "linha": 700
          },
          {
            "rotulo": "Descrição",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Descrição do produto...",
            "linha": 701
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 702
          },
          {
            "rotulo": "Cor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: Preto · Limite 60 caracteres",
            "linha": 703
          },
          {
            "rotulo": "Aro (mm)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: 54 · Limite 3 caracteres",
            "linha": 704
          },
          {
            "rotulo": "Ponte (mm)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: 18 · Limite 3 caracteres",
            "linha": 705
          },
          {
            "rotulo": "Haste (mm)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: 140 · Limite 3 caracteres",
            "linha": 706
          }
        ],
        "acoes": [
          "Voltar",
          "Ajuda sobre esta tela",
          "Informações Gerais",
          "Dados fiscais",
          "Preços e Estoque por Loja",
          "Selecione",
          "Adicionar fotos",
          "Cancelar",
          "Criar Produto"
        ],
        "colunas": [],
        "secoes": [
          "Novo Produto",
          "Armação (opcional)",
          "Fotos"
        ],
        "capturas": [
          "capturas/S-28.jpg"
        ],
        "secoesLinha": 690,
        "acoesLinha": 692,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-29",
        "titulo": "Inventário",
        "linha": 712,
        "ancora": "s-29",
        "campos": [],
        "acoes": [
          "Posição",
          "Inventário",
          "Ajuda sobre esta tela",
          "Novo inventário"
        ],
        "colunas": [],
        "secoes": [
          "Inventário"
        ],
        "capturas": [
          "capturas/S-29.jpg"
        ],
        "secoesLinha": 716,
        "acoesLinha": 718,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-30",
        "titulo": "Fornecedores",
        "linha": 724,
        "ancora": "s-30",
        "campos": [
          {
            "rotulo": "Nome fantasia ou razão social",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome fantasia ou razão social",
            "linha": 734
          }
        ],
        "acoes": [
          "Entrada de mercadoria",
          "Fornecedores",
          "Ajuda sobre esta tela",
          "Adicionar fornecedor"
        ],
        "colunas": [],
        "secoes": [
          "Fornecedores",
          "Filtros e Pesquisa"
        ],
        "capturas": [
          "capturas/S-30.jpg"
        ],
        "secoesLinha": 728,
        "acoesLinha": 730,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-31",
        "titulo": "Nova entrada",
        "linha": 740,
        "ancora": "s-31",
        "campos": [
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 750
          },
          {
            "rotulo": "Número da NF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Opcional · Limite 60 caracteres",
            "linha": 751
          },
          {
            "rotulo": "Código de barras",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Escaneie ou digite",
            "linha": 752
          },
          {
            "rotulo": "Ou busque o produto",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 753
          },
          {
            "rotulo": "Frete",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 754
          },
          {
            "rotulo": "Outras despesas",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 755
          },
          {
            "rotulo": "Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Limite 1000 caracteres",
            "linha": 756
          },
          {
            "rotulo": "Lançar",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 757
          },
          {
            "rotulo": "Parcelas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1 · Máx. 60",
            "linha": 758
          },
          {
            "rotulo": "Intervalo (dias)",
            "tipo": "number",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Mín. 1 · Máx. 365",
            "linha": 759
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 760
          }
        ],
        "acoes": [
          "Voltar",
          "Ajuda sobre esta tela",
          "Importar XML da NF-e",
          "Selecione",
          "01/12/2026",
          "Selecione um produto...",
          "31/12/2026",
          "Automática: Mercadorias",
          "Confirmar entrada"
        ],
        "colunas": [],
        "secoes": [
          "Nova entrada de mercadoria",
          "Nota fiscal",
          "Itens",
          "Nenhum item",
          "Custos adicionais",
          "Conta a pagar"
        ],
        "capturas": [
          "capturas/S-31.jpg"
        ],
        "secoesLinha": 744,
        "acoesLinha": 746,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-32",
        "titulo": "DRE",
        "linha": 766,
        "ancora": "s-32",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 776
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 777
          }
        ],
        "acoes": [
          "Fluxo de caixa",
          "DRE",
          "Giro de estoque",
          "Pessoas",
          "Ajuda sobre esta tela",
          "Exportar",
          "Ainda sem vendas? Ver como fica o DRE no exemplo",
          "Últimos 12 meses",
          "Ótica Demonstração Tonni"
        ],
        "colunas": [],
        "secoes": [
          "DRE simplificado"
        ],
        "capturas": [
          "capturas/S-32.jpg"
        ],
        "secoesLinha": 770,
        "acoesLinha": 772,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-33",
        "titulo": "Giro de estoque",
        "linha": 783,
        "ancora": "s-33",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 793
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 794
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 795
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 796
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 797
          },
          {
            "rotulo": "Giro e curva ABC Repor Parados",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Giro e curva ABC, Repor, Parados",
            "linha": 798
          }
        ],
        "acoes": [
          "Fluxo de caixa",
          "DRE",
          "Giro de estoque",
          "Pessoas",
          "Ajuda sobre esta tela",
          "Período",
          "01/12/2025 - 01/12/2026",
          "Todas",
          "Selecione",
          "Giro e curva ABC",
          "Repor",
          "Parados"
        ],
        "colunas": [],
        "secoes": [
          "Giro de estoque",
          "Filtros"
        ],
        "capturas": [
          "capturas/S-33.jpg"
        ],
        "secoesLinha": 787,
        "acoesLinha": 789,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-34",
        "titulo": "Pessoas",
        "linha": 804,
        "ancora": "s-34",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 814
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 815
          }
        ],
        "acoes": [
          "Fluxo de caixa",
          "DRE",
          "Giro de estoque",
          "Pessoas",
          "Ajuda sobre esta tela",
          "Exportar",
          "Últimos 12 meses",
          "Ótica Demonstração Tonni"
        ],
        "colunas": [],
        "secoes": [
          "Pessoas"
        ],
        "capturas": [
          "capturas/S-34.jpg"
        ],
        "secoesLinha": 808,
        "acoesLinha": 810,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-35",
        "titulo": "Ranking de vendas",
        "linha": 821,
        "ancora": "s-35",
        "campos": [
          {
            "rotulo": "Período",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 831
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 832
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 833
          },
          {
            "rotulo": "Ranking visível para a equipe",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 834
          }
        ],
        "acoes": [
          "Metas",
          "Ranking de vendas",
          "Ajuda sobre esta tela",
          "Período",
          "01/12/2026 - 31/12/2026",
          "Todas",
          "Todos"
        ],
        "colunas": [],
        "secoes": [
          "Ranking de vendas",
          "Filtros",
          "Vendedores"
        ],
        "capturas": [
          "capturas/S-35.jpg"
        ],
        "secoesLinha": 825,
        "acoesLinha": 827,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-36",
        "titulo": "Regras",
        "linha": 840,
        "ancora": "s-36",
        "campos": [
          {
            "rotulo": "Simples Avançado Simular",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Simples, Avançado, Simular",
            "linha": 850
          }
        ],
        "acoes": [
          "Fechamento",
          "Regras",
          "Ajuda sobre esta tela",
          "Fechamento mensal",
          "Simples",
          "Avançado",
          "Simular"
        ],
        "colunas": [],
        "secoes": [
          "Comissões"
        ],
        "capturas": [
          "capturas/S-36.jpg"
        ],
        "secoesLinha": 844,
        "acoesLinha": 846,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-37",
        "titulo": "Colaboradores",
        "linha": 856,
        "ancora": "s-37",
        "campos": [
          {
            "rotulo": "Buscar por nome, cargo ou CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Buscar por nome, cargo ou CPF",
            "linha": 866
          },
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 867
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 868
          },
          {
            "rotulo": "Vínculo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 869
          }
        ],
        "acoes": [
          "Folha de pagamento",
          "Colaboradores",
          "Ajuda sobre esta tela",
          "Novo colaborador",
          "Situação",
          "Loja",
          "Vínculo"
        ],
        "colunas": [],
        "secoes": [
          "Colaboradores"
        ],
        "capturas": [
          "capturas/S-37.jpg"
        ],
        "secoesLinha": 860,
        "acoesLinha": 862,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-38",
        "titulo": "Lojas",
        "linha": 875,
        "ancora": "s-38",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Editar",
          "Excluir"
        ],
        "colunas": [],
        "secoes": [
          "Lojas",
          "Ótica Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-38.jpg"
        ],
        "secoesLinha": 879,
        "acoesLinha": 881,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-39",
        "titulo": "Usuários e Permissões",
        "linha": 887,
        "ancora": "s-39",
        "campos": [
          {
            "rotulo": "Usuários Funções",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Usuários, Funções",
            "linha": 901
          }
        ],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Usuários",
          "Funções",
          "Adicionar Usuário",
          "Editar",
          "Excluir"
        ],
        "colunas": [
          "Usuário",
          "Status",
          "Permissões",
          "Ações"
        ],
        "secoes": [
          "Usuários e Permissões",
          "Gestão de Usuários"
        ],
        "capturas": [
          "capturas/S-39.jpg"
        ],
        "secoesLinha": 891,
        "acoesLinha": 893,
        "colunasLinha": 895,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-40",
        "titulo": "Contas financeiras",
        "linha": 907,
        "ancora": "s-40",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Nova conta"
        ],
        "colunas": [],
        "secoes": [
          "Contas financeiras",
          "Conta padrão por forma de pagamento",
          "Ótica Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-40.jpg"
        ],
        "secoesLinha": 911,
        "acoesLinha": 913,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-41",
        "titulo": "Numeração",
        "linha": 919,
        "ancora": "s-41",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Numeração"
        ],
        "capturas": [
          "capturas/S-41.jpg"
        ],
        "secoesLinha": 923,
        "acoesLinha": 925,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-42",
        "titulo": "Cashback",
        "linha": 931,
        "ancora": "s-42",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Cashback"
        ],
        "capturas": [
          "capturas/S-42.jpg"
        ],
        "secoesLinha": 935,
        "acoesLinha": 937,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-43",
        "titulo": "Perfil da ótica",
        "linha": 943,
        "ancora": "s-43",
        "campos": [
          {
            "rotulo": "Mostrar todos os módulos no menu",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 953
          }
        ],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Óculos de grau sob encomenda OS e laboratório",
          "Exame de vista na loja Agenda de consultas",
          "Venda no crediário, carnê ou cheque Contas a receber",
          "Salvar"
        ],
        "colunas": [],
        "secoes": [
          "Perfil da ótica",
          "O que faz parte do dia a dia? (marque quantos quiser)",
          "Quem trabalha na ótica?",
          "Por onde você quer começar? (opcional)",
          "No menu hoje"
        ],
        "capturas": [
          "capturas/S-43.jpg"
        ],
        "secoesLinha": 947,
        "acoesLinha": 949,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-44",
        "titulo": "Formas de pagamento",
        "linha": 959,
        "ancora": "s-44",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Formas de pagamento"
        ],
        "capturas": [
          "capturas/S-44.jpg"
        ],
        "secoesLinha": 963,
        "acoesLinha": 965,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-45",
        "titulo": "Integrações",
        "linha": 971,
        "ancora": "s-45",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Integrações"
        ],
        "capturas": [
          "capturas/S-45.jpg"
        ],
        "secoesLinha": 975,
        "acoesLinha": 977,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-46",
        "titulo": "Categorias de produto",
        "linha": 983,
        "ancora": "s-46",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Adicionar Categoria"
        ],
        "colunas": [],
        "secoes": [
          "Categorias"
        ],
        "capturas": [
          "capturas/S-46.jpg"
        ],
        "secoesLinha": 987,
        "acoesLinha": 989,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-47",
        "titulo": "Grifes",
        "linha": 995,
        "ancora": "s-47",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Adicionar Grife"
        ],
        "colunas": [],
        "secoes": [
          "Grifes"
        ],
        "capturas": [
          "capturas/S-47.jpg"
        ],
        "secoesLinha": 999,
        "acoesLinha": 1001,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-48",
        "titulo": "Tipos de Unidade",
        "linha": 1007,
        "ancora": "s-48",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Adicionar Tipo de Unidade"
        ],
        "colunas": [],
        "secoes": [
          "Tipos de Unidade"
        ],
        "capturas": [
          "capturas/S-48.jpg"
        ],
        "secoesLinha": 1011,
        "acoesLinha": 1013,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-49",
        "titulo": "Materiais de lente",
        "linha": 1019,
        "ancora": "s-49",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Novo material"
        ],
        "colunas": [],
        "secoes": [
          "Materiais"
        ],
        "capturas": [
          "capturas/S-49.jpg"
        ],
        "secoesLinha": 1023,
        "acoesLinha": 1025,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-50",
        "titulo": "Tratamentos de lente",
        "linha": 1031,
        "ancora": "s-50",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Novo tratamento"
        ],
        "colunas": [],
        "secoes": [
          "Tratamentos"
        ],
        "capturas": [
          "capturas/S-50.jpg"
        ],
        "secoesLinha": 1035,
        "acoesLinha": 1037,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-51",
        "titulo": "Categorias financeiras",
        "linha": 1043,
        "ancora": "s-51",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Nova categoria"
        ],
        "colunas": [],
        "secoes": [
          "Categorias financeiras"
        ],
        "capturas": [
          "capturas/S-51.jpg"
        ],
        "secoesLinha": 1047,
        "acoesLinha": 1049,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-52",
        "titulo": "Assinatura",
        "linha": 1055,
        "ancora": "s-52",
        "campos": [
          {
            "rotulo": "Nota fiscal para Ótica Demonstração Tonni",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1065
          }
        ],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela",
          "Gerenciar assinatura",
          "Cadastrar cartão",
          "Pagar com Pix a cada fatura",
          "Configurar nota fiscal",
          "Nota fiscal para Ótica Demonstração Tonni",
          "contato@linceoticas.com.br"
        ],
        "colunas": [],
        "secoes": [
          "Assinatura",
          "Período de avaliação",
          "Forma de pagamento",
          "Resumo do plano",
          "O que está incluído",
          "Nota fiscal por loja"
        ],
        "capturas": [
          "capturas/S-52.jpg"
        ],
        "secoesLinha": 1059,
        "acoesLinha": 1061,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-53",
        "titulo": "Exportar dados",
        "linha": 1071,
        "ancora": "s-53",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Exportar dados"
        ],
        "capturas": [
          "capturas/S-53.jpg"
        ],
        "secoesLinha": 1075,
        "acoesLinha": 1077,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-54",
        "titulo": "Notificações",
        "linha": 1083,
        "ancora": "s-54",
        "campos": [],
        "acoes": [
          "Lojas",
          "Usuários e Permissões",
          "Contas financeiras",
          "Numeração",
          "Cashback",
          "Perfil da ótica",
          "Formas de pagamento",
          "Integrações",
          "Categorias de produto",
          "Grifes",
          "Tipos de Unidade",
          "Materiais de lente",
          "Tratamentos de lente",
          "Categorias financeiras",
          "Assinatura",
          "Exportar dados",
          "Notificações",
          "Ajuda sobre esta tela"
        ],
        "colunas": [],
        "secoes": [
          "Notificações"
        ],
        "capturas": [
          "capturas/S-54.jpg"
        ],
        "secoesLinha": 1087,
        "acoesLinha": 1089,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-55",
        "titulo": "Novo cliente · Formulário",
        "linha": 1095,
        "ancora": "s-55",
        "campos": [
          {
            "rotulo": "Nome Completo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1105
          },
          {
            "rotulo": "CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 000.000.000-00 · Limite 14 caracteres",
            "linha": 1106
          },
          {
            "rotulo": "RG",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 00.000.000-0 · Limite 12 caracteres",
            "linha": 1107
          },
          {
            "rotulo": "Tipo de Cliente",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1108
          },
          {
            "rotulo": "Gênero",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1109
          },
          {
            "rotulo": "CEP",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 00000-000 · Limite 9 caracteres",
            "linha": 1110
          },
          {
            "rotulo": "Rua",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1111
          },
          {
            "rotulo": "Número",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1112
          },
          {
            "rotulo": "Complemento (Opcional)",
            "tipo": "text",
            "obrigatorio": "Opcional",
            "formato": "Exemplo · Apartamento, sala, etc.",
            "linha": 1113
          },
          {
            "rotulo": "Bairro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1114
          },
          {
            "rotulo": "Cidade",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1115
          },
          {
            "rotulo": "Estado",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · SP",
            "linha": 1116
          },
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · cliente@email.com",
            "linha": 1117
          },
          {
            "rotulo": "Limite de crediário",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Sem limite · Mín. 0 · Passo 0.01",
            "linha": 1118
          }
        ],
        "acoes": [
          "Pessoa Física",
          "Selecione uma data",
          "Masculino",
          "Buscar CEP",
          "Adicionar Telefone",
          "Cancelar",
          "Criar Cliente",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Novo Cliente",
          "Informações Pessoais",
          "Endereço",
          "Informações de Contato"
        ],
        "capturas": [
          "capturas/S-55.jpg"
        ],
        "secoesLinha": 1099,
        "acoesLinha": 1101,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-56",
        "titulo": "Cliente fictício gravado na listagem",
        "linha": 1124,
        "ancora": "s-56",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, CPF/CNPJ, RG ou e-mail",
            "linha": 1136
          },
          {
            "rotulo": "Tipo de Cliente",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1137
          },
          {
            "rotulo": "20",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1138
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Importar Clientes",
          "Importar Receitas",
          "Importar Histórico",
          "Novo cliente",
          "Card view",
          "Table view",
          "Todos os Tipos",
          "Visualizar detalhes",
          "Editar",
          "Excluir",
          "20",
          "Página anterior",
          "1",
          "Próxima página"
        ],
        "colunas": [],
        "secoes": [
          "Clientes",
          "Filtros e Pesquisa",
          "Cliente Ótico De Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-56.jpg"
        ],
        "secoesLinha": 1128,
        "acoesLinha": 1130,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-57",
        "titulo": "Ficha do cliente fictício",
        "linha": 1144,
        "ancora": "s-57",
        "campos": [
          {
            "rotulo": "Ordens de Serviço 0 Pedidos de Venda 0 Receitas 0 Contas a Receber",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Ordens de Serviço 0, Pedidos de Venda 0, Receitas 0, Contas a Receber",
            "linha": 1154
          }
        ],
        "acoes": [
          "Voltar",
          "Editar",
          "Excluir",
          "Ordens de Serviço 0",
          "Pedidos de Venda 0",
          "Receitas 0",
          "Contas a Receber"
        ],
        "colunas": [],
        "secoes": [
          "Cliente Ótico de Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-57.jpg"
        ],
        "secoesLinha": 1148,
        "acoesLinha": 1150,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-58",
        "titulo": "Ficha do cliente · Receitas",
        "linha": 1160,
        "ancora": "s-58",
        "campos": [
          {
            "rotulo": "Ordens de Serviço 0 Pedidos de Venda 0 Receitas 0 Contas a Receber",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Ordens de Serviço 0, Pedidos de Venda 0, Receitas 0, Contas a Receber",
            "linha": 1170
          }
        ],
        "acoes": [
          "Voltar",
          "Editar",
          "Excluir",
          "Ordens de Serviço 0",
          "Pedidos de Venda 0",
          "Receitas 0",
          "Contas a Receber",
          "Criar primeira receita"
        ],
        "colunas": [],
        "secoes": [
          "Cliente Ótico de Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-58.jpg"
        ],
        "secoesLinha": 1164,
        "acoesLinha": 1166,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-59",
        "titulo": "Criar receita pela ficha do cliente",
        "linha": 1176,
        "ancora": "s-59",
        "campos": [
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1188
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1189
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1190
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1191
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1192
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1193
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1194
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1195
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1196
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1197
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1198
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1199
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1200
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1201
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1202
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1203
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1204
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1205
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1206
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1207
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1208
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1209
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: CRM-SP 123456 · Limite 50 caracteres",
            "linha": 1210
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicione observações...",
            "linha": 1211
          },
          {
            "rotulo": "Data da Receita",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1212
          },
          {
            "rotulo": "Data de Validade",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1213
          },
          {
            "rotulo": "Arquivo da receita",
            "tipo": "anexo",
            "obrigatorio": "Opcional",
            "formato": "A tela oferece JPG, JPEG ou PNG até 10 MB no anexo manual",
            "linha": 1214
          }
        ],
        "acoes": [
          "Ler receita pela foto",
          "Confira as medidas com o pupilômetro.",
          "Selecione um médico...",
          "Selecione uma data",
          "Clique para fazer upload ou arraste e solte JPG, JPEG, PNG até 10MB",
          "Tirar foto pelo celular",
          "Cancelar",
          "Criar receita",
          "Close"
        ],
        "colunas": [
          "Esférico",
          "Cilíndrico",
          "Eixo",
          "Altura",
          "DNP"
        ],
        "secoes": [
          "Criar nova receita"
        ],
        "capturas": [
          "capturas/S-59.jpg"
        ],
        "secoesLinha": 1180,
        "acoesLinha": 1182,
        "colunasLinha": 1184,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-60",
        "titulo": "Receita gravada na ficha",
        "linha": 1220,
        "ancora": "s-60",
        "campos": [
          {
            "rotulo": "Adição",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Ordens de Serviço 0, Pedidos de Venda 0, Receitas 1, Contas a Receber",
            "linha": 1234
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1235
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1236
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1237
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1238
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1239
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1240
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1241
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1242
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1243
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1244
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1245
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1246
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1247
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1248
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1249
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1250
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1251
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1252
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1253
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1254
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1255
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1256
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · - · Limite 50 caracteres",
            "linha": 1257
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · -",
            "linha": 1258
          }
        ],
        "acoes": [
          "Voltar",
          "Editar",
          "Excluir",
          "Ordens de Serviço 0",
          "Pedidos de Venda 0",
          "Receitas 1",
          "Contas a Receber",
          "Criar nova receita",
          "Imprimir",
          "Remover",
          "Selecione um médico...",
          "Selecione uma data"
        ],
        "colunas": [
          "Esférico",
          "Cilíndrico",
          "Eixo",
          "Altura",
          "DNP"
        ],
        "secoes": [
          "Cliente Ótico de Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-60.jpg"
        ],
        "secoesLinha": 1224,
        "acoesLinha": 1226,
        "colunasLinha": 1228,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-61",
        "titulo": "Novo Produto · Dados fiscais",
        "linha": 1264,
        "ancora": "s-61",
        "campos": [
          {
            "rotulo": "Nome do Produto *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: Óculos Ray-Ban Aviator",
            "linha": 1274
          },
          {
            "rotulo": "SKU *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: RB3025",
            "linha": 1275
          },
          {
            "rotulo": "Código de barras (GTIN/EAN)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · SEM GTIN · Limite 14 caracteres",
            "linha": 1276
          },
          {
            "rotulo": "Controlar estoque",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1277
          },
          {
            "rotulo": "Tipo",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Informações Gerais, Dados fiscais, Preços e Estoque por Loja",
            "linha": 1278
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1279
          },
          {
            "rotulo": "NCM",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: 9003.11.00 · Limite 10 caracteres",
            "linha": 1280
          },
          {
            "rotulo": "CEST",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Só se o NCM tiver · Limite 9 caracteres",
            "linha": 1281
          },
          {
            "rotulo": "Origem",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1282
          },
          {
            "rotulo": "ICMS-ST retido pelo fornecedor",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1283
          },
          {
            "rotulo": "CST IBS/CBS",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Padrão: 000 · Limite 3 caracteres",
            "linha": 1284
          },
          {
            "rotulo": "cClassTrib",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Padrão: 000001 · Limite 6 caracteres",
            "linha": 1285
          }
        ],
        "acoes": [
          "Voltar",
          "Ajuda sobre esta tela",
          "Ler etiqueta da armação",
          "Informações Gerais",
          "Dados fiscais",
          "Preços e Estoque por Loja",
          "Da categoria (mercadoria se não tiver)",
          "Não informada",
          "Cancelar",
          "Criar e ler outra etiqueta",
          "Criar Produto"
        ],
        "colunas": [],
        "secoes": [
          "Novo Produto"
        ],
        "capturas": [
          "capturas/S-61.jpg"
        ],
        "secoesLinha": 1268,
        "acoesLinha": 1270,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-62",
        "titulo": "Novo Produto · Preços e Estoque por Loja",
        "linha": 1291,
        "ancora": "s-62",
        "campos": [
          {
            "rotulo": "Nome do Produto *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: Óculos Ray-Ban Aviator",
            "linha": 1301
          },
          {
            "rotulo": "SKU *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: RB3025",
            "linha": 1302
          },
          {
            "rotulo": "Código de barras (GTIN/EAN)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · SEM GTIN · Limite 14 caracteres",
            "linha": 1303
          },
          {
            "rotulo": "Controlar estoque",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1304
          },
          {
            "rotulo": "Preço de Custo (R$)",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Informações Gerais, Dados fiscais, Preços e Estoque por Loja",
            "linha": 1305
          },
          {
            "rotulo": "Preço de Custo (R$)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1306
          },
          {
            "rotulo": "Preço de Venda (R$)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1307
          },
          {
            "rotulo": "Estoque inicial",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0 · Mín. 0",
            "linha": 1308
          },
          {
            "rotulo": "Estoque mínimo",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1309
          },
          {
            "rotulo": "Localização na loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: Vitrine 2, Gaveta B3 · Limite 100 caracteres",
            "linha": 1310
          }
        ],
        "acoes": [
          "Voltar",
          "Ajuda sobre esta tela",
          "Ler etiqueta da armação",
          "Informações Gerais",
          "Dados fiscais",
          "Preços e Estoque por Loja",
          "Cancelar",
          "Criar e ler outra etiqueta",
          "Criar Produto"
        ],
        "colunas": [],
        "secoes": [
          "Novo Produto",
          "Ótica Demonstração Tonni"
        ],
        "capturas": [
          "capturas/S-62.jpg"
        ],
        "secoesLinha": 1295,
        "acoesLinha": 1297,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-63",
        "titulo": "Produto de teste gravado",
        "linha": 1316,
        "ancora": "s-63",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, descrição ou SKU",
            "linha": 1328
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1329
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1330
          },
          {
            "rotulo": "Dados fiscais",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1331
          },
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1332
          },
          {
            "rotulo": "30",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1333
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Estoque",
          "Reajustar preços",
          "Definir NCM",
          "Importar Produtos",
          "Novo Produto",
          "Card view",
          "Table view",
          "Todas",
          "Todos",
          "Ativos",
          "Editar",
          "Arquivar",
          "Excluir",
          "30",
          "Página anterior",
          "1",
          "Próxima página"
        ],
        "colunas": [],
        "secoes": [
          "Produtos",
          "Filtros e Pesquisa",
          "Armação Fictícia Tonni"
        ],
        "capturas": [
          "capturas/S-63.jpg"
        ],
        "secoesLinha": 1320,
        "acoesLinha": 1322,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-64",
        "titulo": "Nova ordem de serviço · Formulário completo",
        "linha": 1339,
        "ancora": "s-64",
        "campos": [
          {
            "rotulo": "Status Inicial *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1349
          },
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1350
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1351
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1352
          },
          {
            "rotulo": "Laboratório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1353
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1354
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1355
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1356
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1357
          },
          {
            "rotulo": "Material",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1358
          },
          {
            "rotulo": "Coloração",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: incolor",
            "linha": 1359
          },
          {
            "rotulo": "Tratamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1360
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1361
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1362
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1363
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1364
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1365
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1366
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1367
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1368
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1369
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1370
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1371
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta ordem de serviço...",
            "linha": 1372
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1373
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1374
          },
          {
            "rotulo": "Tipo de Lente",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Pronta ou Surfaçada",
            "linha": 1375
          },
          {
            "rotulo": "Local de Montagem",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Loja ou Laboratório",
            "linha": 1376
          },
          {
            "rotulo": "Armação própria",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1377
          },
          {
            "rotulo": "Segue armação",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1378
          },
          {
            "rotulo": "Formato",
            "tipo": "seleção única",
            "obrigatorio": "Opcional",
            "formato": "Oito formas gráficas",
            "linha": 1379
          },
          {
            "rotulo": "Data prometida",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1380
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Inicial",
          "Ótica Demonstração Tonni",
          "Sem data",
          "Pessoa Demo Tonni",
          "Sem laboratório",
          "Selecione um cliente...",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Selecione o material",
          "Selecione o tratamento",
          "Limpar seleção",
          "Selecione o tipo",
          "Selecionar cliente",
          "Explicar para o cliente",
          "Selecionar tipo",
          "Adicionar Pagamento"
        ],
        "colunas": [],
        "secoes": [
          "Ordem de Serviço",
          "Detalhes",
          "Adicionar produtos e serviços",
          "Receita",
          "Lente",
          "Armação",
          "Observações",
          "Resumo do Pedido",
          "Pagamento Antecipado (Sinal)"
        ],
        "capturas": [
          "capturas/S-64.jpg"
        ],
        "secoesLinha": 1343,
        "acoesLinha": 1345,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-65",
        "titulo": "Nova OS · Receita habilitada após selecionar cliente",
        "linha": 1386,
        "ancora": "s-65",
        "campos": [
          {
            "rotulo": "Status Inicial *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1400
          },
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1401
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1402
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1403
          },
          {
            "rotulo": "Laboratório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1404
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1405
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1406
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1407
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1408
          },
          {
            "rotulo": "Adição",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1409
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1410
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1411
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1412
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1413
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1414
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1415
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1416
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1417
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1418
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1419
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1420
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1421
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1422
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1423
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1424
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1425
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1426
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1427
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1428
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1429
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1430
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1431
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: CRM-SP 123456 · Limite 50 caracteres",
            "linha": 1432
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicione observações...",
            "linha": 1433
          },
          {
            "rotulo": "Material",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1434
          },
          {
            "rotulo": "Coloração",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: incolor",
            "linha": 1435
          },
          {
            "rotulo": "Tratamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1436
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1437
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1438
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1439
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1440
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1441
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1442
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1443
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1444
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1445
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1446
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1447
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta ordem de serviço...",
            "linha": 1448
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1449
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1450
          },
          {
            "rotulo": "Tipo de Lente",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Pronta ou Surfaçada",
            "linha": 1451
          },
          {
            "rotulo": "Local de Montagem",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Loja ou Laboratório",
            "linha": 1452
          },
          {
            "rotulo": "Armação própria",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1453
          },
          {
            "rotulo": "Segue armação",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1454
          },
          {
            "rotulo": "Formato",
            "tipo": "seleção única",
            "obrigatorio": "Opcional",
            "formato": "Oito formas gráficas",
            "linha": 1455
          },
          {
            "rotulo": "Data prometida",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1456
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Inicial",
          "Ótica Demonstração Tonni",
          "Sem data",
          "Pessoa Demo Tonni",
          "Sem laboratório",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Criar nova receita",
          "Ler receita pela foto",
          "Confira as medidas com o pupilômetro.",
          "Selecione um médico...",
          "Selecione uma data",
          "Clique para fazer upload ou arraste e solte JPG, JPEG, PNG até 10MB",
          "Tirar foto pelo celular",
          "Selecione o material",
          "Selecione o tratamento",
          "Limpar seleção",
          "Selecione o tipo",
          "Adicionar item",
          "Explicar para o cliente",
          "Selecionar tipo",
          "Adicionar Pagamento"
        ],
        "colunas": [
          "Esférico",
          "Cilíndrico",
          "Eixo",
          "Altura",
          "DNP"
        ],
        "secoes": [
          "Ordem de Serviço",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Receita",
          "Nova receita",
          "Lente",
          "Armação",
          "Observações",
          "Resumo do Pedido",
          "Pagamento Antecipado (Sinal)"
        ],
        "capturas": [
          "capturas/S-65.jpg"
        ],
        "secoesLinha": 1390,
        "acoesLinha": 1392,
        "colunasLinha": 1394,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-66",
        "titulo": "Nova OS · Validação da diagonal",
        "linha": 1462,
        "ancora": "s-66",
        "campos": [
          {
            "rotulo": "Status Inicial *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1476
          },
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1477
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1478
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1479
          },
          {
            "rotulo": "Laboratório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1480
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1481
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1482
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1483
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1484
          },
          {
            "rotulo": "Adição",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1485
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1486
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1487
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1488
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1489
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1490
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1491
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1492
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1493
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1494
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1495
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1496
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1497
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1498
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1499
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1500
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1501
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1502
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1503
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1504
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1505
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1506
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1507
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: CRM-SP 123456 · Limite 50 caracteres",
            "linha": 1508
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicione observações...",
            "linha": 1509
          },
          {
            "rotulo": "Material",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1510
          },
          {
            "rotulo": "Coloração",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: incolor",
            "linha": 1511
          },
          {
            "rotulo": "Tratamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1512
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1513
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1514
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1515
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1516
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1517
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1518
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1519
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1520
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1521
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1522
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1523
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta ordem de serviço...",
            "linha": 1524
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1525
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1526
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1527
          },
          {
            "rotulo": "Desconto em R$",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1528
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1529
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1530
          },
          {
            "rotulo": "Tipo de Lente",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Pronta ou Surfaçada",
            "linha": 1531
          },
          {
            "rotulo": "Local de Montagem",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Loja ou Laboratório",
            "linha": 1532
          },
          {
            "rotulo": "Armação própria",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1533
          },
          {
            "rotulo": "Segue armação",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1534
          },
          {
            "rotulo": "Formato",
            "tipo": "seleção única",
            "obrigatorio": "Opcional",
            "formato": "Oito formas gráficas",
            "linha": 1535
          },
          {
            "rotulo": "Data prometida",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1536
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Inicial",
          "Ótica Demonstração Tonni",
          "Sem data",
          "Pessoa Demo Tonni",
          "Sem laboratório",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "02/12/2026, não se expira",
          "Ler receita pela foto",
          "Confira as medidas com o pupilômetro.",
          "Selecione um médico...",
          "Selecione uma data",
          "Clique para fazer upload ou arraste e solte JPG, JPEG, PNG até 10MB",
          "Tirar foto pelo celular",
          "Selecione o material",
          "Selecione o tratamento",
          "Limpar seleção",
          "Selecione o tipo",
          "Confirmar Pedido",
          "Explicar para o cliente",
          "Selecionar tipo",
          "Metade",
          "Tudo",
          "Adicionar Pagamento"
        ],
        "colunas": [
          "Esférico",
          "Cilíndrico",
          "Eixo",
          "Altura",
          "DNP"
        ],
        "secoes": [
          "Ordem de Serviço",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Receita",
          "Receita selecionada (Expirada)",
          "Lente",
          "Armação",
          "Observações",
          "Resumo do Pedido",
          "Pagamento Antecipado (Sinal)"
        ],
        "capturas": [
          "capturas/S-66.jpg"
        ],
        "secoesLinha": 1466,
        "acoesLinha": 1468,
        "colunasLinha": 1470,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-67",
        "titulo": "Nova OS · Receita existente e item adicionado",
        "linha": 1542,
        "ancora": "s-67",
        "campos": [
          {
            "rotulo": "Status Inicial *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1556
          },
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1557
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1558
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1559
          },
          {
            "rotulo": "Laboratório",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1560
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1561
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1562
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1563
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1564
          },
          {
            "rotulo": "Adição",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1565
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1566
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1567
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1568
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1569
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1570
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1571
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1572
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1573
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1574
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1575
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1576
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1577
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1578
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1579
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1580
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1581
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1582
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1583
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1584
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1585
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1586
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1587
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: CRM-SP 123456 · Limite 50 caracteres",
            "linha": 1588
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicione observações...",
            "linha": 1589
          },
          {
            "rotulo": "Material",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1590
          },
          {
            "rotulo": "Coloração",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: incolor",
            "linha": 1591
          },
          {
            "rotulo": "Tratamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1592
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1593
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1594
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1595
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1596
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1597
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1598
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1599
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1600
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1601
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1602
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1603
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta ordem de serviço...",
            "linha": 1604
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1605
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1606
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1607
          },
          {
            "rotulo": "Desconto em R$",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1608
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1609
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1610
          },
          {
            "rotulo": "Tipo de Lente",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Pronta ou Surfaçada",
            "linha": 1611
          },
          {
            "rotulo": "Local de Montagem",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Loja ou Laboratório",
            "linha": 1612
          },
          {
            "rotulo": "Armação própria",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1613
          },
          {
            "rotulo": "Segue armação",
            "tipo": "seleção única",
            "obrigatorio": "A confirmar",
            "formato": "Sim ou Não",
            "linha": 1614
          },
          {
            "rotulo": "Formato",
            "tipo": "seleção única",
            "obrigatorio": "Opcional",
            "formato": "Oito formas gráficas",
            "linha": 1615
          },
          {
            "rotulo": "Data prometida",
            "tipo": "data",
            "obrigatorio": "Opcional",
            "formato": "Calendário",
            "linha": 1616
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Inicial",
          "Ótica Demonstração Tonni",
          "Sem data",
          "Pessoa Demo Tonni",
          "Sem laboratório",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "02/12/2026, não se expira",
          "Ler receita pela foto",
          "Confira as medidas com o pupilômetro.",
          "Selecione um médico...",
          "Selecione uma data",
          "Clique para fazer upload ou arraste e solte JPG, JPEG, PNG até 10MB",
          "Tirar foto pelo celular",
          "Selecione o material",
          "Selecione o tratamento",
          "Limpar seleção",
          "Selecione o tipo",
          "Confirmar Pedido",
          "Explicar para o cliente",
          "Selecionar tipo",
          "Metade",
          "Tudo",
          "Adicionar Pagamento"
        ],
        "colunas": [
          "Esférico",
          "Cilíndrico",
          "Eixo",
          "Altura",
          "DNP"
        ],
        "secoes": [
          "Ordem de Serviço",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Receita",
          "Receita selecionada (Expirada)",
          "Lente",
          "Armação",
          "Observações",
          "Resumo do Pedido",
          "Pagamento Antecipado (Sinal)"
        ],
        "capturas": [
          "capturas/S-67.jpg"
        ],
        "secoesLinha": 1546,
        "acoesLinha": 1548,
        "colunasLinha": 1550,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-68",
        "titulo": "Detalhe da ordem de serviço gravada",
        "linha": 1622,
        "ancora": "s-68",
        "campos": [
          {
            "rotulo": "ID da OS",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1636
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1637
          },
          {
            "rotulo": "Data de Criação",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1638
          },
          {
            "rotulo": "Data de Atualização",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1639
          },
          {
            "rotulo": "Data prometida",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1640
          },
          {
            "rotulo": "Vendedor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1641
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · Adicionar observações...",
            "linha": 1642
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1643
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1644
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1645
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1646
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1647
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1648
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1649
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1650
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1651
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1652
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1653
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1654
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1655
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1656
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1657
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1658
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1659
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1660
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1661
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1662
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1663
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1664
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · - · Limite 50 caracteres",
            "linha": 1665
          },
          {
            "rotulo": "Observações Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · -",
            "linha": 1666
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1667
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1668
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1669
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1670
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1671
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1672
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1673
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1674
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1675
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1676
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1677
          },
          {
            "rotulo": "Laboratório desta OS",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1678
          }
        ],
        "acoes": [
          "Voltar",
          "Link de acompanhamento",
          "Imprimir",
          "Atividades",
          "Criar Pedido de Venda",
          "Editar",
          "Inicial",
          "Selecione um médico...",
          "Selecione uma data",
          "Limpar seleção",
          "Selecione o tipo",
          "Explicar para o cliente",
          "Ajuda sobre esta tela",
          "Sem laboratório",
          "Informar"
        ],
        "colunas": [
          "Esf. Esférico",
          "Cil. Cilíndrico",
          "Eixo",
          "Alt. Altura",
          "DNP"
        ],
        "secoes": [
          "OS-2026-1",
          "Informações da Ordem",
          "Informações do Cliente",
          "Itens do Pedido",
          "Informações da Receita",
          "Receita selecionada (Expirada)",
          "Armação",
          "Resumo Financeiro",
          "Pagamentos",
          "Laboratório",
          "Custo do laboratório"
        ],
        "capturas": [
          "capturas/S-68.jpg"
        ],
        "secoesLinha": 1626,
        "acoesLinha": 1628,
        "colunasLinha": 1630,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-69",
        "titulo": "Estoque após reservar duas unidades pela OS",
        "linha": 1684,
        "ancora": "s-69",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, SKU ou código de barras",
            "linha": 1698
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1699
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1700
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1701
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1702
          },
          {
            "rotulo": "Abaixo do mínimo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1703
          },
          {
            "rotulo": "Sem giro há 90 dias",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1704
          },
          {
            "rotulo": "50",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1705
          }
        ],
        "acoes": [
          "Posição",
          "Inventário",
          "Ajuda sobre esta tela",
          "Todas",
          "Selecione",
          "Armação Fictícia Tonni",
          "Detalhes em Ótica Demonstração Tonni",
          "50",
          "Página anterior",
          "1",
          "Próxima página"
        ],
        "colunas": [
          "Produto",
          "Ótica Demonstração Tonni"
        ],
        "secoes": [
          "Estoque",
          "Filtros"
        ],
        "capturas": [
          "capturas/S-69.jpg"
        ],
        "secoesLinha": 1688,
        "acoesLinha": 1690,
        "colunasLinha": 1692,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-70",
        "titulo": "Estoque · Detalhes da posição por loja",
        "linha": 1711,
        "ancora": "s-70",
        "campos": [],
        "acoes": [
          "OS-2026-1",
          "Editar localização"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 1715,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-71",
        "titulo": "Editar ordem de serviço",
        "linha": 1721,
        "ancora": "s-71",
        "campos": [
          {
            "rotulo": "ID da OS",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1733
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1734
          },
          {
            "rotulo": "Data de Criação",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1735
          },
          {
            "rotulo": "Data de Atualização",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1736
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1737
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicionar observações...",
            "linha": 1738
          },
          {
            "rotulo": "Adição",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1739
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1740
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1741
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1742
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1743
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1744
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1745
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1746
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1747
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1748
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1749
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1750
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1751
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1752
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1753
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1754
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1755
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1756
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0°",
            "linha": 1757
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1758
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1759
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1760
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1761
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: CRM-SP 123456 · Limite 50 caracteres",
            "linha": 1762
          },
          {
            "rotulo": "Observações Observações",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Adicione observações...",
            "linha": 1763
          },
          {
            "rotulo": "Material",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1764
          },
          {
            "rotulo": "Coloração",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: incolor",
            "linha": 1765
          },
          {
            "rotulo": "Tratamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1766
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1767
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1768
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1769
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1770
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1771
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1772
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1773
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1774
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1775
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1776
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1777
          }
        ],
        "acoes": [
          "Voltar",
          "Cancelar",
          "Salvar",
          "Inicial",
          "Sem data",
          "Pessoa Demo Tonni",
          "Ler receita pela foto",
          "Confira as medidas com o pupilômetro.",
          "Selecione um médico...",
          "Selecione uma data",
          "Clique para fazer upload ou arraste e solte JPG, JPEG, PNG até 10MB",
          "Tirar foto pelo celular",
          "Selecione o material",
          "Selecione o tratamento",
          "Limpar seleção",
          "Selecione o tipo",
          "Informar"
        ],
        "colunas": [
          "Esf. Esférico",
          "Cil. Cilíndrico",
          "Eixo",
          "Alt. Altura",
          "DNP"
        ],
        "secoes": [
          "OS-2026-1",
          "Informações da Ordem",
          "Informações do Cliente",
          "Itens do Pedido",
          "Informações da Receita",
          "Receita selecionada (Expirada)",
          "Lente",
          "Armação",
          "Resumo Financeiro",
          "Pagamentos",
          "Custo do laboratório"
        ],
        "capturas": [
          "capturas/S-71.jpg"
        ],
        "secoesLinha": 1725,
        "acoesLinha": 1727,
        "colunasLinha": 1729,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-72",
        "titulo": "OS · Serviço encaminhado",
        "linha": 1783,
        "ancora": "s-72",
        "campos": [
          {
            "rotulo": "ID da OS",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1797
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1798
          },
          {
            "rotulo": "Data de Criação",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1799
          },
          {
            "rotulo": "Data de Atualização",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1800
          },
          {
            "rotulo": "Data prometida",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1801
          },
          {
            "rotulo": "Vendedor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1802
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · Adicionar observações...",
            "linha": 1803
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1804
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1805
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1806
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1807
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1808
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1809
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1810
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1811
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1812
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1813
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1814
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1815
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1816
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1817
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1818
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1819
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1820
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1821
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1822
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1823
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1824
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1825
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · - · Limite 50 caracteres",
            "linha": 1826
          },
          {
            "rotulo": "Observações Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · -",
            "linha": 1827
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1828
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1829
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1830
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1831
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1832
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1833
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1834
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1835
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1836
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1837
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1838
          },
          {
            "rotulo": "Laboratório desta OS",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1839
          }
        ],
        "acoes": [
          "Voltar",
          "Link de acompanhamento",
          "Imprimir",
          "Atividades",
          "Criar Pedido de Venda",
          "Editar",
          "Serviço encaminhado",
          "Selecione um médico...",
          "Selecione uma data",
          "Limpar seleção",
          "Selecione o tipo",
          "Explicar para o cliente",
          "Ajuda sobre esta tela",
          "Sem laboratório",
          "Informar"
        ],
        "colunas": [
          "Esf. Esférico",
          "Cil. Cilíndrico",
          "Eixo",
          "Alt. Altura",
          "DNP"
        ],
        "secoes": [
          "OS-2026-1",
          "Informações da Ordem",
          "Informações do Cliente",
          "Itens do Pedido",
          "Informações da Receita",
          "Receita selecionada (Expirada)",
          "Armação",
          "Resumo Financeiro",
          "Pagamentos",
          "Laboratório",
          "Custo do laboratório"
        ],
        "capturas": [
          "capturas/S-72.jpg"
        ],
        "secoesLinha": 1787,
        "acoesLinha": 1789,
        "colunasLinha": 1791,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-73",
        "titulo": "OS · Retorno do laboratório",
        "linha": 1845,
        "ancora": "s-73",
        "campos": [
          {
            "rotulo": "ID da OS",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1859
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1860
          },
          {
            "rotulo": "Data de Criação",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1861
          },
          {
            "rotulo": "Data de Atualização",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1862
          },
          {
            "rotulo": "Data prometida",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1863
          },
          {
            "rotulo": "Vendedor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1864
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · Adicionar observações...",
            "linha": 1865
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1866
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1867
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1868
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1869
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1870
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1871
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1872
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1873
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1874
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1875
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1876
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1877
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1878
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1879
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1880
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1881
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1882
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 1883
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1884
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1885
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 1886
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1887
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · - · Limite 50 caracteres",
            "linha": 1888
          },
          {
            "rotulo": "Observações Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · -",
            "linha": 1889
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1890
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1891
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1892
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1893
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1894
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1895
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1896
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1897
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1898
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1899
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 1900
          },
          {
            "rotulo": "Laboratório desta OS",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1901
          }
        ],
        "acoes": [
          "Voltar",
          "Link de acompanhamento",
          "Imprimir",
          "Atividades",
          "Criar Pedido de Venda",
          "Editar",
          "Retorno do laboratório",
          "Selecione um médico...",
          "Selecione uma data",
          "Limpar seleção",
          "Selecione o tipo",
          "Explicar para o cliente",
          "Ajuda sobre esta tela",
          "Sem laboratório",
          "Informar"
        ],
        "colunas": [
          "Esf. Esférico",
          "Cil. Cilíndrico",
          "Eixo",
          "Alt. Altura",
          "DNP"
        ],
        "secoes": [
          "OS-2026-1",
          "Informações da Ordem",
          "Informações do Cliente",
          "Itens do Pedido",
          "Informações da Receita",
          "Receita selecionada (Expirada)",
          "Armação",
          "Resumo Financeiro",
          "Pagamentos",
          "Laboratório",
          "Custo do laboratório"
        ],
        "capturas": [
          "capturas/S-73.jpg"
        ],
        "secoesLinha": 1849,
        "acoesLinha": 1851,
        "colunasLinha": 1853,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-74",
        "titulo": "Nova venda a partir da OS",
        "linha": 1907,
        "ancora": "s-74",
        "campos": [
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1919
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1920
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1921
          },
          {
            "rotulo": "Ordem de serviço",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1922
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1923
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1924
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1925
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1926
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1927
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1928
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta venda...",
            "linha": 1929
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1930
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1931
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1932
          },
          {
            "rotulo": "Desconto em R$",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1933
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Ótica Demonstração Tonni",
          "Pessoa Demo Tonni",
          "Dividir com outro vendedor",
          "OS-2026-1 - Cliente Ótico de Demonstração Tonni",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Selecionar tipo",
          "Metade",
          "Tudo",
          "Adicionar Pagamento",
          "Definir pagamento",
          "Confirmar Pedido"
        ],
        "colunas": [],
        "secoes": [
          "Venda",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Pagamentos",
          "Observações",
          "Resumo do Pedido"
        ],
        "capturas": [
          "capturas/S-74.jpg"
        ],
        "secoesLinha": 1911,
        "acoesLinha": 1913,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-75",
        "titulo": "Venda · Campos condicionais do crediário",
        "linha": 1939,
        "ancora": "s-75",
        "campos": [
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1949
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1950
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1951
          },
          {
            "rotulo": "Ordem de serviço",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1952
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1953
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1954
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1955
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1956
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1957
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1958
          },
          {
            "rotulo": "Parcelas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1",
            "linha": 1959
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta venda...",
            "linha": 1960
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1961
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1962
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1963
          },
          {
            "rotulo": "Desconto em R$",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1964
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Ótica Demonstração Tonni",
          "Pessoa Demo Tonni",
          "Dividir com outro vendedor",
          "OS-2026-1 - Cliente Ótico de Demonstração Tonni",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Crediário (venda a prazo)",
          "Metade",
          "Tudo",
          "dd/mm/aaaa",
          "Adicionar Pagamento",
          "Definir pagamento",
          "Confirmar Pedido"
        ],
        "colunas": [],
        "secoes": [
          "Venda",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Pagamentos",
          "Observações",
          "Resumo do Pedido"
        ],
        "capturas": [
          "capturas/S-75.jpg"
        ],
        "secoesLinha": 1943,
        "acoesLinha": 1945,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-76",
        "titulo": "Venda · Crediário de duas parcelas",
        "linha": 1970,
        "ancora": "s-76",
        "campos": [
          {
            "rotulo": "Data de registro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1982
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1983
          },
          {
            "rotulo": "Vendedor *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1984
          },
          {
            "rotulo": "Ordem de serviço",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 1985
          },
          {
            "rotulo": "Cliente *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1986
          },
          {
            "rotulo": "Produto *",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 1987
          },
          {
            "rotulo": "Quantidade *",
            "tipo": "number",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Mín. 1 · Máx. 999",
            "linha": 1988
          },
          {
            "rotulo": "Preço Unitário *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1989
          },
          {
            "rotulo": "Tipo de Pagamento",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 1990
          },
          {
            "rotulo": "Valor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1991
          },
          {
            "rotulo": "Parcelas",
            "tipo": "number",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Mín. 1",
            "linha": 1992
          },
          {
            "rotulo": "Notas e Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Digite quaisquer notas adicionais, instruções especiais ou observações para esta venda...",
            "linha": 1993
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1994
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1995
          },
          {
            "rotulo": "0",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0",
            "linha": 1996
          },
          {
            "rotulo": "Desconto em R$",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 1997
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Descartar rascunho",
          "Ótica Demonstração Tonni",
          "Pessoa Demo Tonni",
          "Dividir com outro vendedor",
          "OS-2026-1 - Cliente Ótico de Demonstração Tonni",
          "Cliente Ótico de Demonstração Tonni",
          "Editar",
          "Selecione um produto...",
          "Adicionar ao pedido",
          "Crediário (venda a prazo)",
          "dd/mm/aaaa",
          "Adicionar Pagamento",
          "Confirmar Pedido"
        ],
        "colunas": [],
        "secoes": [
          "Venda",
          "Detalhes",
          "Informações do Cliente Editar",
          "Adicionar produtos e serviços",
          "Pagamentos",
          "Observações",
          "Resumo do Pedido"
        ],
        "capturas": [
          "capturas/S-76.jpg"
        ],
        "secoesLinha": 1974,
        "acoesLinha": 1976,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-77",
        "titulo": "Venda gravada a partir da ordem de serviço",
        "linha": 2003,
        "ancora": "s-77",
        "campos": [],
        "acoes": [
          "Voltar",
          "Imprimir (A4)",
          "Escolher o formato da impressão",
          "Imprimir carnê",
          "Cancelar venda",
          "OS-2026-1",
          "Ajuda sobre esta tela",
          "Dados fiscais da loja",
          "Armação Fictícia Tonni",
          "Emitir NFC-e"
        ],
        "colunas": [],
        "secoes": [
          "Venda 2026-1",
          "Informações do Pedido",
          "Informações do Cliente",
          "Itens do Pedido",
          "Nota fiscal",
          "Resumo Financeiro",
          "Pagamentos"
        ],
        "capturas": [
          "capturas/S-77.jpg"
        ],
        "secoesLinha": 2007,
        "acoesLinha": 2009,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-78",
        "titulo": "Contas a receber · Títulos gerados pelo crediário",
        "linha": 2017,
        "ancora": "s-78",
        "campos": [
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2031
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2032
          },
          {
            "rotulo": "Selecionar todos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2033
          },
          {
            "rotulo": "Selecionar título 1",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2034
          },
          {
            "rotulo": "Selecionar título 2",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2035
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Título avulso",
          "Todas",
          "Ótica Demonstração Tonni",
          "Qualquer data",
          "Selecionar todos",
          "Selecionar título 1",
          "Dar baixa",
          "Selecionar título 2"
        ],
        "colunas": [
          "Cliente",
          "Documento",
          "Parcela",
          "Vencimento",
          "Valor",
          "Recebido",
          "Saldo",
          "Situação",
          "Forma"
        ],
        "secoes": [
          "Contas a Receber",
          "Títulos"
        ],
        "capturas": [
          "capturas/S-78.jpg"
        ],
        "secoesLinha": 2021,
        "acoesLinha": 2023,
        "colunasLinha": 2025,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-79",
        "titulo": "Estoque após conversão da OS em venda",
        "linha": 2041,
        "ancora": "s-79",
        "campos": [
          {
            "rotulo": "Buscar",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome, SKU ou código de barras",
            "linha": 2055
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2056
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2057
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2058
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2059
          },
          {
            "rotulo": "Abaixo do mínimo",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2060
          },
          {
            "rotulo": "Sem giro há 90 dias",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2061
          },
          {
            "rotulo": "50",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2062
          }
        ],
        "acoes": [
          "Posição",
          "Inventário",
          "Ajuda sobre esta tela",
          "Todas",
          "Selecione",
          "Armação Fictícia Tonni",
          "Detalhes em Ótica Demonstração Tonni",
          "50",
          "Página anterior",
          "1",
          "Próxima página"
        ],
        "colunas": [
          "Produto",
          "Ótica Demonstração Tonni"
        ],
        "secoes": [
          "Estoque",
          "Filtros"
        ],
        "capturas": [
          "capturas/S-79.jpg"
        ],
        "secoesLinha": 2045,
        "acoesLinha": 2047,
        "colunasLinha": 2049,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-80",
        "titulo": "OS após a venda vinculada",
        "linha": 2068,
        "ancora": "s-80",
        "campos": [
          {
            "rotulo": "ID da OS",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2082
          },
          {
            "rotulo": "Status",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2083
          },
          {
            "rotulo": "Data de Criação",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2084
          },
          {
            "rotulo": "Data de Atualização",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2085
          },
          {
            "rotulo": "Data prometida",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2086
          },
          {
            "rotulo": "Vendedor",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2087
          },
          {
            "rotulo": "Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · Adicionar observações...",
            "linha": 2088
          },
          {
            "rotulo": "Esférico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2089
          },
          {
            "rotulo": "Cilíndrico · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2090
          },
          {
            "rotulo": "Eixo · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 2091
          },
          {
            "rotulo": "Altura · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2092
          },
          {
            "rotulo": "DNP · Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2093
          },
          {
            "rotulo": "Esférico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2094
          },
          {
            "rotulo": "Cilíndrico · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2095
          },
          {
            "rotulo": "Eixo · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 2096
          },
          {
            "rotulo": "Altura · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2097
          },
          {
            "rotulo": "DNP · Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2098
          },
          {
            "rotulo": "Esférico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2099
          },
          {
            "rotulo": "Cilíndrico · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2100
          },
          {
            "rotulo": "Eixo · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 2101
          },
          {
            "rotulo": "Altura · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2102
          },
          {
            "rotulo": "DNP · Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2103
          },
          {
            "rotulo": "Esférico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2104
          },
          {
            "rotulo": "Cilíndrico · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2105
          },
          {
            "rotulo": "Eixo · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0°",
            "linha": 2106
          },
          {
            "rotulo": "Altura · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2107
          },
          {
            "rotulo": "DNP · Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2108
          },
          {
            "rotulo": "Adição",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · +0,00 · Limite 6 caracteres",
            "linha": 2109
          },
          {
            "rotulo": "Nome do Médico",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2110
          },
          {
            "rotulo": "CRM",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · - · Limite 50 caracteres",
            "linha": 2111
          },
          {
            "rotulo": "Observações Observações",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · -",
            "linha": 2112
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2113
          },
          {
            "rotulo": "Aro",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2114
          },
          {
            "rotulo": "Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2115
          },
          {
            "rotulo": "Aro + Ponte",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2116
          },
          {
            "rotulo": "Maior Diagonal",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2117
          },
          {
            "rotulo": "Altura Vertical",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2118
          },
          {
            "rotulo": "Distância Pupilar",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2119
          },
          {
            "rotulo": "Longe OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2120
          },
          {
            "rotulo": "Longe OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2121
          },
          {
            "rotulo": "Perto OD",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2122
          },
          {
            "rotulo": "Perto OE",
            "tipo": "text",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "Exemplo · 0",
            "linha": 2123
          }
        ],
        "acoes": [
          "Voltar",
          "Link de acompanhamento",
          "Imprimir",
          "Atividades",
          "Criar Pedido de Venda",
          "Concluído",
          "Selecione um médico...",
          "Selecione uma data",
          "Limpar seleção",
          "Selecione o tipo",
          "Informar"
        ],
        "colunas": [
          "Esf. Esférico",
          "Cil. Cilíndrico",
          "Eixo",
          "Alt. Altura",
          "DNP"
        ],
        "secoes": [
          "OS-2026-1",
          "Informações da Ordem",
          "Informações do Cliente",
          "Itens do Pedido",
          "Informações da Receita",
          "Receita selecionada (Expirada)",
          "Armação",
          "Resumo Financeiro",
          "Pagamentos",
          "Custo do laboratório"
        ],
        "capturas": [
          "capturas/S-80.jpg"
        ],
        "secoesLinha": 2072,
        "acoesLinha": 2074,
        "colunasLinha": 2076,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-81",
        "titulo": "PDV · Abertura de caixa",
        "linha": 2129,
        "ancora": "s-81",
        "campos": [
          {
            "rotulo": "0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0,00",
            "linha": 2139
          }
        ],
        "acoes": [
          "Cancelar",
          "Confirmar abertura do caixa para 01/12/2026",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Abrir caixa"
        ],
        "capturas": [
          "capturas/S-81.jpg"
        ],
        "secoesLinha": 2133,
        "acoesLinha": 2135,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-82",
        "titulo": "Clientes · Importar planilha",
        "linha": 2145,
        "ancora": "s-82",
        "campos": [],
        "acoes": [
          "Baixar modelo",
          "Cancelar",
          "Continuar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Importar clientes"
        ],
        "capturas": [
          "capturas/S-82.jpg"
        ],
        "secoesLinha": 2149,
        "acoesLinha": 2151,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-83",
        "titulo": "Clientes · Importar receitas",
        "linha": 2157,
        "ancora": "s-83",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Continuar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Importar receitas"
        ],
        "capturas": [
          "capturas/S-83.jpg"
        ],
        "secoesLinha": 2161,
        "acoesLinha": 2163,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-84",
        "titulo": "Clientes · Importar histórico",
        "linha": 2169,
        "ancora": "s-84",
        "campos": [],
        "acoes": [
          "Cancelar",
          "Continuar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Importar histórico do sistema anterior"
        ],
        "capturas": [
          "capturas/S-84.jpg"
        ],
        "secoesLinha": 2173,
        "acoesLinha": 2175,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-85",
        "titulo": "Agenda · Novo agendamento",
        "linha": 2181,
        "ancora": "s-85",
        "campos": [
          {
            "rotulo": "Profissional",
            "tipo": "combobox",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "A confirmar",
            "linha": 2191
          },
          {
            "rotulo": "Horário",
            "tipo": "time",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Passo 300",
            "linha": 2192
          },
          {
            "rotulo": "Duração",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2193
          },
          {
            "rotulo": "Cliente",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · Nome do cliente",
            "linha": 2194
          },
          {
            "rotulo": "Telefone (opcional)",
            "tipo": "tel",
            "obrigatorio": "Opcional",
            "formato": "Exemplo · (11) 99999-9999",
            "linha": 2195
          },
          {
            "rotulo": "Valor informativo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 2196
          },
          {
            "rotulo": "Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2197
          }
        ],
        "acoes": [
          "Pessoa Demo Tonni",
          "terça, 01/12/2026",
          "30 min",
          "Salvar agendamento",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Novo agendamento",
          "Horário",
          "Cliente e contato",
          "Detalhes"
        ],
        "capturas": [
          "capturas/S-85.jpg"
        ],
        "secoesLinha": 2185,
        "acoesLinha": 2187,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-86",
        "titulo": "Agenda · Disponibilidade",
        "linha": 2203,
        "ancora": "s-86",
        "campos": [
          {
            "rotulo": "Profissional",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2213
          }
        ],
        "acoes": [
          "Selecione",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Disponibilidade"
        ],
        "capturas": [
          "capturas/S-86.jpg"
        ],
        "secoesLinha": 2207,
        "acoesLinha": 2209,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-87",
        "titulo": "Produtos · Reajuste de preços",
        "linha": 2219,
        "ancora": "s-87",
        "campos": [
          {
            "rotulo": "Reajuste",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2229
          },
          {
            "rotulo": "Percentual (%)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 10",
            "linha": 2230
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2231
          },
          {
            "rotulo": "Arredondamento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2232
          }
        ],
        "acoes": [
          "Aumentar",
          "Ótica Demonstração Tonni",
          "Não arredondar (centavos)",
          "Cancelar",
          "Aplicar a 1 produto(s)",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Reajustar preços"
        ],
        "capturas": [
          "capturas/S-87.jpg"
        ],
        "secoesLinha": 2223,
        "acoesLinha": 2225,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-88",
        "titulo": "Produtos · Definir NCM",
        "linha": 2238,
        "ancora": "s-88",
        "campos": [
          {
            "rotulo": "NCM",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · ex: 9003.11.00 · Limite 10 caracteres",
            "linha": 2248
          },
          {
            "rotulo": "Origem",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2249
          }
        ],
        "acoes": [
          "Não alterar",
          "Cancelar",
          "Aplicar a 1 produto(s)",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Definir NCM"
        ],
        "capturas": [
          "capturas/S-88.jpg"
        ],
        "secoesLinha": 2242,
        "acoesLinha": 2244,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-89",
        "titulo": "Contas a receber · Título avulso",
        "linha": 2255,
        "ancora": "s-89",
        "campos": [
          {
            "rotulo": "Cliente",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2265
          },
          {
            "rotulo": "Descrição",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Aluguel sala 2",
            "linha": 2266
          },
          {
            "rotulo": "Valor total",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Passo 0.01",
            "linha": 2267
          },
          {
            "rotulo": "Parcelas",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 1",
            "linha": 2268
          },
          {
            "rotulo": "Forma",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2269
          }
        ],
        "acoes": [
          "Selecione um cliente...",
          "dd/mm/aaaa",
          "Crediário",
          "Cancelar",
          "Criar título",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Novo título avulso"
        ],
        "capturas": [
          "capturas/S-89.jpg"
        ],
        "secoesLinha": 2259,
        "acoesLinha": 2261,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-90",
        "titulo": "Contas a pagar · Nova conta",
        "linha": 2275,
        "ancora": "s-90",
        "campos": [
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "Indisponível no estado atual",
            "formato": "A confirmar",
            "linha": 2285
          },
          {
            "rotulo": "Fornecedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2286
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2287
          },
          {
            "rotulo": "Descrição",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Descreva a despesa, opcional...",
            "linha": 2288
          },
          {
            "rotulo": "Número do Documento",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex: NF-001234",
            "linha": 2289
          },
          {
            "rotulo": "R$ 0,00",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 2290
          },
          {
            "rotulo": "Marcar como pago",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2291
          }
        ],
        "acoes": [
          "Ótica Demonstração Tonni",
          "Selecionar fornecedor",
          "Selecione uma categoria...",
          "Tirar foto pelo celular",
          "Parcela única",
          "Múltiplas Parcelas",
          "Recorrente",
          "Selecione uma data",
          "Registrar Despesa",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Criar nova despesa"
        ],
        "capturas": [
          "capturas/S-90.jpg"
        ],
        "secoesLinha": 2279,
        "acoesLinha": 2281,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-91",
        "titulo": "Metas · Novo objetivo",
        "linha": 2297,
        "ancora": "s-91",
        "campos": [
          {
            "rotulo": "Meta de",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2307
          },
          {
            "rotulo": "Vendedor",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2308
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2309
          },
          {
            "rotulo": "Vendas líquidas (R$)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: 30000",
            "linha": 2310
          },
          {
            "rotulo": "Bônus ao bater (R$)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Opcional",
            "linha": 2311
          },
          {
            "rotulo": "Número de vendas",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Opcional",
            "linha": 2312
          },
          {
            "rotulo": "Ticket médio (R$)",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Opcional",
            "linha": 2313
          }
        ],
        "acoes": [
          "Vendedor",
          "Escolha",
          "Todas as lojas",
          "Faixa",
          "Cancelar",
          "Salvar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Nova meta"
        ],
        "capturas": [
          "capturas/S-91.jpg"
        ],
        "secoesLinha": 2301,
        "acoesLinha": 2303,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-92",
        "titulo": "Folha · Nova folha",
        "linha": 2319,
        "ancora": "s-92",
        "campos": [
          {
            "rotulo": "Competência",
            "tipo": "month",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2329
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2330
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2331
          }
        ],
        "acoes": [
          "Folha mensal",
          "Todas as lojas",
          "Em branco",
          "Cancelar",
          "Criar folha",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Nova folha"
        ],
        "capturas": [
          "capturas/S-92.jpg"
        ],
        "secoesLinha": 2323,
        "acoesLinha": 2325,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-93",
        "titulo": "Estoque · Novo inventário",
        "linha": 2337,
        "ancora": "s-93",
        "campos": [
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2347
          },
          {
            "rotulo": "Categoria",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2348
          },
          {
            "rotulo": "Grife",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2349
          },
          {
            "rotulo": "Localização",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2350
          },
          {
            "rotulo": "Contagem às cegas",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2351
          },
          {
            "rotulo": "Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: inventário anual para o fechamento contábil · Limite 500 caracteres",
            "linha": 2352
          }
        ],
        "acoes": [
          "Ótica Demonstração Tonni",
          "Todas",
          "Cancelar",
          "Iniciar contagem",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Novo inventário"
        ],
        "capturas": [
          "capturas/S-93.jpg"
        ],
        "secoesLinha": 2341,
        "acoesLinha": 2343,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-94",
        "titulo": "Fornecedores · Novo fornecedor",
        "linha": 2358,
        "ancora": "s-94",
        "campos": [
          {
            "rotulo": "CNPJ *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · 00.000.000/0000-00 · Limite 18 caracteres",
            "linha": 2368
          },
          {
            "rotulo": "Nome Fantasia *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: Fornecimentos Ópticos Ltda",
            "linha": 2369
          },
          {
            "rotulo": "Razão Social *",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · ex: Fornecimentos Ópticos Corporação",
            "linha": 2370
          },
          {
            "rotulo": "Email",
            "tipo": "tablist",
            "obrigatorio": "A confirmar",
            "formato": "Abas · Informações Básicas, Endereço, Informações Fiscais, Contatos, Integração",
            "linha": 2371
          },
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · contato@fornecedor.com",
            "linha": 2372
          },
          {
            "rotulo": "Website",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · https://fornecedor.com",
            "linha": 2373
          },
          {
            "rotulo": "Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Observações adicionais sobre o fornecedor...",
            "linha": 2374
          }
        ],
        "acoes": [
          "Buscar CNPJ",
          "Informações Básicas",
          "Endereço",
          "Informações Fiscais",
          "Contatos",
          "Integração",
          "Cancelar",
          "Criar Fornecedor",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Adicionar Novo Fornecedor"
        ],
        "capturas": [
          "capturas/S-94.jpg"
        ],
        "secoesLinha": 2362,
        "acoesLinha": 2364,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-95",
        "titulo": "Folha · Novo colaborador",
        "linha": 2380,
        "ancora": "s-95",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Nome completo",
            "linha": 2390
          },
          {
            "rotulo": "CPF",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 000.000.000-00 · Limite 14 caracteres",
            "linha": 2391
          },
          {
            "rotulo": "Cargo",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: Vendedor",
            "linha": 2392
          },
          {
            "rotulo": "Vínculo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2393
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2394
          },
          {
            "rotulo": "Login no sistema",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2395
          },
          {
            "rotulo": "Salário base",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 2396
          },
          {
            "rotulo": "VA/VR por mês",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 2397
          },
          {
            "rotulo": "Recebe vale-transporte",
            "tipo": "switch",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2398
          },
          {
            "rotulo": "Chave PIX",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2399
          },
          {
            "rotulo": "Dados bancários",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Banco, agência e conta",
            "linha": 2400
          },
          {
            "rotulo": "Observações",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2401
          }
        ],
        "acoes": [
          "CLT",
          "Nenhuma",
          "Sem login",
          "Sem data",
          "Cancelar",
          "Salvar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Novo colaborador"
        ],
        "capturas": [
          "capturas/S-95.jpg"
        ],
        "secoesLinha": 2384,
        "acoesLinha": 2386,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-96",
        "titulo": "Contas financeiras · Nova conta",
        "linha": 2407,
        "ancora": "s-96",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Ex.: Banco do Brasil",
            "linha": 2417
          },
          {
            "rotulo": "Tipo",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2418
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2419
          },
          {
            "rotulo": "Saldo inicial",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · R$ 0,00",
            "linha": 2420
          }
        ],
        "acoes": [
          "Banco",
          "Todas as lojas",
          "Selecione uma data",
          "Cancelar",
          "Salvar",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Nova conta"
        ],
        "capturas": [
          "capturas/S-96.jpg"
        ],
        "secoesLinha": 2411,
        "acoesLinha": 2413,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-97",
        "titulo": "Contas a receber · Baixa de parcela",
        "linha": 2426,
        "ancora": "s-97",
        "campos": [
          {
            "rotulo": "Valor recebido",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Mín. 0 · Passo 0.01",
            "linha": 2436
          },
          {
            "rotulo": "Juros",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0,00 · Mín. 0 · Passo 0.01",
            "linha": 2437
          },
          {
            "rotulo": "Multa",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0,00 · Mín. 0 · Passo 0.01",
            "linha": 2438
          },
          {
            "rotulo": "Desconto",
            "tipo": "number",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 0,00 · Mín. 0 · Passo 0.01",
            "linha": 2439
          },
          {
            "rotulo": "Forma de recebimento",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2440
          },
          {
            "rotulo": "Observação",
            "tipo": "textarea",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2441
          },
          {
            "rotulo": "Data da baixa",
            "tipo": "data",
            "obrigatorio": "A confirmar",
            "formato": "Sugere a data atual",
            "linha": 2442
          }
        ],
        "acoes": [
          "01/12/2026",
          "Dinheiro",
          "Cancelar",
          "Registrar baixa",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Dar baixa"
        ],
        "capturas": [
          "capturas/S-97.jpg"
        ],
        "secoesLinha": 2430,
        "acoesLinha": 2432,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-98",
        "titulo": "Contas a receber · Confirmação da baixa parcial",
        "linha": 2448,
        "ancora": "s-98",
        "campos": [],
        "acoes": [
          "Fechar",
          "Imprimir recibo",
          "Close"
        ],
        "colunas": [],
        "secoes": [
          "Baixa registrada"
        ],
        "capturas": [],
        "secoesLinha": 2452,
        "acoesLinha": 2454,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-99",
        "titulo": "Contas a receber · Saldo de baixa parcial",
        "linha": 2462,
        "ancora": "s-99",
        "campos": [
          {
            "rotulo": "Situação",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2474
          },
          {
            "rotulo": "Loja",
            "tipo": "combobox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2475
          },
          {
            "rotulo": "Selecionar todos",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2476
          },
          {
            "rotulo": "Selecionar título 1",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2477
          },
          {
            "rotulo": "Selecionar título 2",
            "tipo": "checkbox",
            "obrigatorio": "A confirmar",
            "formato": "A confirmar",
            "linha": 2478
          }
        ],
        "acoes": [
          "Ajuda sobre esta tela",
          "Título avulso",
          "Todas",
          "Ótica Demonstração Tonni",
          "Qualquer data",
          "Selecionar todos",
          "Selecionar título 1",
          "Histórico",
          "Dar baixa",
          "Selecionar título 2"
        ],
        "colunas": [
          "Cliente",
          "Documento",
          "Parcela",
          "Vencimento",
          "Valor",
          "Recebido",
          "Saldo",
          "Situação",
          "Forma"
        ],
        "secoes": [
          "Contas a Receber",
          "Títulos"
        ],
        "capturas": [
          "capturas/S-99.jpg"
        ],
        "secoesLinha": 2466,
        "acoesLinha": 2468,
        "colunasLinha": 2470,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-100",
        "titulo": "Ótica Exemplo · Visão com dados de demonstração",
        "linha": 2484,
        "ancora": "s-100",
        "campos": [],
        "acoes": [
          "Voltar para a minha ótica",
          "Ajuda sobre esta tela",
          "Vendas do Mês",
          "Estoque Baixo",
          "Aniversariantes da Semana",
          "Recuperados nos últimos 90 dias",
          "Cashback em aberto",
          "Parado há 180+ dias",
          "Vendas da Semana",
          "Estoque Baixo (3 produtos)",
          "Guess GU2700 Acetato Tartaruga",
          "Prada PR 08YV Acetato Preto",
          "Porsche Design P8372 Titânio",
          "Produtos mais vendidos do mês",
          "Lente Visão Simples 1.67 Filtro Azul",
          "Lente Visão Simples 1.56 Antirreflexo",
          "Lente Multifocal Digital 1.59",
          "Estojo Rígido",
          "Top vendedores do mês"
        ],
        "colunas": [
          "Produto",
          "Atual",
          "Mín.",
          "Total"
        ],
        "secoes": [
          "Painel",
          "Vendas do Mês",
          "Estoque Baixo",
          "Aniversariantes da Semana",
          "Recuperados nos últimos 90 dias",
          "Cashback em aberto",
          "Parado há 180+ dias",
          "Vendas da Semana",
          "Estoque Baixo (3 produtos)",
          "Produtos mais vendidos do mês",
          "Top vendedores do mês"
        ],
        "capturas": [
          "capturas/S-100.jpg"
        ],
        "secoesLinha": 2488,
        "acoesLinha": 2490,
        "colunasLinha": 2492,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-101",
        "titulo": "Ficha do cliente · Receitas após o ciclo completo",
        "linha": 2500,
        "ancora": "s-101",
        "campos": [
          {
            "rotulo": "Receitas",
            "tipo": "Aba com contagem",
            "obrigatorio": "Somente leitura",
            "formato": "Mostrou quatro registros após o ciclo",
            "linha": 2510
          },
          {
            "rotulo": "Situação",
            "tipo": "Indicador",
            "obrigatorio": "Somente leitura",
            "formato": "Válida nos quatro registros exibidos",
            "linha": 2511
          },
          {
            "rotulo": "Esférico, Cilíndrico, Eixo, Altura e DNP",
            "tipo": "Grade por olho",
            "obrigatorio": "Somente leitura",
            "formato": "Longe e Perto, com OD e OE, conforme [a grade de cadastro](#s-59)",
            "linha": 2512
          },
          {
            "rotulo": "Observações",
            "tipo": "Texto",
            "obrigatorio": "Somente leitura",
            "formato": "Mesma observação fictícia nas quatro ocorrências",
            "linha": 2513
          }
        ],
        "acoes": [],
        "colunas": [],
        "secoes": [
          "Histórico de receitas e grades de leitura por olho"
        ],
        "capturas": [
          "capturas/S-101.jpg"
        ],
        "secoesLinha": 2504,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Sua ótica",
        "linha": 2525,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Após criar a conta",
          "Nome da ótica e nome da pessoa necessários; WhatsApp e CEP da loja opcionais",
          "Nome da ótica compõe o endereço. CEP pode sugerir endereço. A ajuda descreve confirmação de e-mail com aviso de reenvio.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/comecar/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Painel e primeiros passos",
        "linha": 2526,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Painel",
          "Loja, vendas do mês e semana, estoque baixo e parado, aniversários, retornos, produtos, vendedores e lista inicial",
          "O painel começa com dados de exemplo até existir venda própria. A lista inicial leva ao cadastro e às configurações.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/painel/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Ótica Exemplo",
        "linha": 2527,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Rodapé do menu → Ver a Ótica Exemplo",
          "Empresa de exemplo, faixa de leitura, atalhos e dados simulados",
          "A demo fica disponível após entrar. Permite consultar outras telas com dados sem misturar os dados da ótica própria.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/comecar/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Personalização do menu e painel",
        "linha": 2528,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Menu → personalização",
          "Menus, atalhos e cartões; confirmar o conjunto pela sessão",
          "Permite ajustar a navegação e a composição do painel.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/personalizar-menu/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Clientes e ficha",
        "linha": 2529,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes → lista ou detalhe",
          "Busca de clientes, contatos, histórico de compras, receitas e OS; filtro Com cashback quando disponível",
          "Lista abre ficha e permite criar, editar e excluir conforme permissão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-cliente/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-06",
        "titulo": "Novo cliente",
        "linha": 2530,
        "ancora": "d-06",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes → Novo cliente ou OS → Novo cliente",
          "Nome completo necessário, CPF ou CNPJ, condição de ICMS, inscrição estadual, e-mail, CEP e endereço, telefones repetíveis, principal, WhatsApp, consentimento e limite de crediário",
          "Inscrição estadual é exigida para PJ contribuinte. Limite em branco não estabelece teto; zero bloqueia crediário. O bloco de WhatsApp depende de loja com automação.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-cliente/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-07",
        "titulo": "Receita e histórico óptico",
        "linha": 2531,
        "ancora": "d-07",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ficha → Receitas ou Nova OS → Receita",
          "Longe/Perto e OD/OE: esférico, cilíndrico, eixo, altura e DNP; adição, médico, CRM, datas, arquivo e observação",
          "Pode ser vinculada a várias OS. Receita criada dentro da OS só entra na ficha ao salvar a OS. A ajuda indica que os campos da grade são opcionais.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-receita/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-08",
        "titulo": "Captura e leitura de receita",
        "linha": 2532,
        "ancora": "d-08",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Editar receita → Ler receita pela foto ou Arquivo",
          "Arquivo de imagem/PDF, QR para celular, prévia de campos lidos e ação de gerar outro código",
          "Com IA habilitada, a leitura propõe valores e sinaliza incertezas; conferência e gravação são etapas distintas. Anexar foto sem OCR também é documentado.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-receita/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-09",
        "titulo": "Medição de DNP e altura",
        "linha": 2533,
        "ancora": "d-09",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Receita em edição → Medir pelo celular",
          "Aro e ponte, câmera, marcações de pupilas e contornos OD/OE, resultado de DNP e altura, confiança e opção de repetir",
          "A medição depende de armação, câmera e permissão de editar receita/OS. A ajuda descreve comparação entre duas capturas, com nova captura quando discordam. Só a confirmação e a gravação levam medidas à receita.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/medir-dnp-e-altura-pela-foto/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-10",
        "titulo": "Retornos de receita",
        "linha": 2534,
        "ancora": "d-10",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Retornos",
          "Cliente, validade e situação; opção de sugerir mensagem, consultar fila ou agir sobre o retorno",
          "Relaciona prazo da receita à ação de contato. A automação depende do canal e da autorização do cliente.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/retornos/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-11",
        "titulo": "Calendário e agendamento",
        "linha": 2535,
        "ancora": "d-11",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agenda → novo horário ou detalhe",
          "Loja, profissional, data, horário, cliente selecionado ou nome livre, telefone, valor informativo, observações; visões Dia e Semana",
          "Se vincular cliente e tiver permissão, o atendimento pode gerar receita ou iniciar OS. O detalhe identifica confirmação, falta e desmarcação.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/agenda/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-12",
        "titulo": "Disponibilidade e bloqueios",
        "linha": 2536,
        "ancora": "d-12",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agenda → Disponibilidade",
          "Profissional, expediente e horários bloqueados; confirmação de alterações",
          "A disponibilidade limita novos horários. Lembretes e resposta do cliente dependem da configuração de WhatsApp.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/agenda/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-13",
        "titulo": "Nova ordem de serviço",
        "linha": 2542,
        "ancora": "d-13",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Novo → Nova OS ou lista de OS",
          "Status inicial, loja, data prometida, vendedor, cliente, produto ou serviço, quantidade, preço, receita, laboratório, tipo de lente, material, coloração, tratamento, montagem, armação, observações, adicional, desconto e sinal",
          "Vendedor padrão vem da sessão; a troca depende de permissão. Cadastros rápidos podem devolver cliente ou produto selecionado. Confirmar pedido gera a OS e reserva o estoque.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/criar-ordem-de-servico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-14",
        "titulo": "Medidas e condições da OS",
        "linha": 2543,
        "ancora": "d-14",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nova OS → Armação ou Sinal",
          "Armação própria, segue armação, formato, tipo, aro, ponte, maior diagonal, altura vertical, distância pupilar, centros ópticos, forma e valor do sinal",
          "Aro + ponte é calculado. Diagonal menor que aro bloqueia a gravação. O sinal reduz o saldo e segue a forma de pagamento escolhida.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/criar-ordem-de-servico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-15",
        "titulo": "Explicar pedido ao cliente",
        "linha": 2544,
        "ancora": "d-15",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nova OS → Resumo do pedido",
          "Descrição sugerida, itens, preço, adicional, desconto e total; texto revisável",
          "Exige item e IA habilitada. Permite copiar ou preparar mensagem após revisar o rascunho.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/criar-ordem-de-servico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-16",
        "titulo": "Lista, etapas e prazos da OS",
        "linha": 2545,
        "ancora": "d-16",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ordens de Serviço → lista, Etapas ou Prazos",
          "Status, data prometida, loja, indicadores de prontas, vencidas e dentro do prazo",
          "Etapas documentadas: Inicial, Serviço encaminhado, Retorno do laboratório, Concluído e Cancelado. Concluído depende de venda. Prazos separam canceladas e OS sem data.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/etapas-da-ordem-de-servico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-17",
        "titulo": "Detalhe, atividades e portal",
        "linha": 2546,
        "ancora": "d-17",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "OS → Abrir, Atividades ou Link de acompanhamento",
          "Data prometida, estado, cliente, anotações, autor e horário; acompanhamento público e PDF com QR",
          "Anotação acrescenta histórico. A página externa reflete as etapas autorizadas; o PDF separa vias para os destinatários.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/etapas-da-ordem-de-servico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-18",
        "titulo": "Configurar laboratório",
        "linha": 2547,
        "ancora": "d-18",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fornecedores → Integração ou Integrações → SysOticaLab",
          "É Laboratório, loja, laboratório e chave de integração por loja",
          "Testar e conectar valida o vínculo. O cartão só aparece quando o recurso é liberado.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/integracao-sysoticalab/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-19",
        "titulo": "Enviar e acompanhar no SysOticaLab",
        "linha": 2548,
        "ancora": "d-19",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "OS → Laboratório → enviar",
          "Tipo e lente por olho, grau da lente se exigido, serviços, armação, prioridade, observação e opção de enviar nome do cliente",
          "Exige esférico e DNP de ao menos um olho, eixo se há cilíndrico e medidas da armação. Rascunho deriva tipo de lente, montagem e tratamento. Após o aceite, a alteração passa pelo laboratório.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/integracao-sysoticalab/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-20",
        "titulo": "Falhas de envio e vínculo de pedido",
        "linha": 2549,
        "ancora": "d-20",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "OS → cartão Laboratório",
          "Motivo de bloqueio, previsão, valor, status remoto e vínculo com pedido existente",
          "Integração distingue indisponibilidade, duplicidade, chave recusada e mudanças após envio. Previsão do laboratório não substitui a data prometida da OS.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/integracao-sysoticalab/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-21",
        "titulo": "Nova venda e PDV",
        "linha": 2550,
        "ancora": "d-21",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → Nova venda ou PDV",
          "Vendedor, cliente necessário, OS em aberto, produto, quantidade, preço, pagamentos, desconto e dados do documento",
          "Ao selecionar a OS, a venda reutiliza o pedido. Pode dividir formas de pagamento. Conferir a diferença entre venda direta e conversão de OS.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/registrar-venda/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-22",
        "titulo": "Detalhe e comprovante da venda",
        "linha": 2551,
        "ancora": "d-22",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → registro → Imprimir",
          "Itens, pagamentos, cashback usado/gerado, saldo e formato de impressão",
          "Comprovante em PDF. A preferência de formato é lembrada pelo navegador.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/registrar-venda/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-23",
        "titulo": "Cancelar venda",
        "linha": 2552,
        "ancora": "d-23",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → registro → cancelar",
          "Motivo e vínculo com nota fiscal",
          "Quando há cancelamento fiscal associado, motivo de pelo menos 15 caracteres. Verificar reversão de estoque, pagamentos e comissões no teste.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/registrar-venda/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-24",
        "titulo": "Cashback em venda e ajuste",
        "linha": 2553,
        "ancora": "d-24",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cliente ou venda → Cashback",
          "Saldo, validade, porcentagem, adicionar/retirar, valor e motivo obrigatório para ajuste",
          "Usar crédito depende de cliente com saldo. Retirada consome primeiro o crédito com vencimento mais próximo e não pode ultrapassar o saldo.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cashback/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-25",
        "titulo": "Cadastro de produto",
        "linha": 2559,
        "ancora": "d-25",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produtos → Novo Produto",
          "Nome e SKU necessários; código de barras, descrição, categoria, grife, fornecedor, unidade, cor, aro, ponte, haste, fotos e dados fiscais",
          "SKU e código de barras não podem repetir entre produtos ativos. Armação é opcional. Categoria pode fornecer NCM. Adições rápidas preenchem a seleção atual.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-produto/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-26",
        "titulo": "Preços, estoque por loja e etiqueta",
        "linha": 2560,
        "ancora": "d-26",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produto → Preços e Estoque por Loja",
          "Preço, custo, estoque inicial, mínimo, localização, controle de saldo e etiqueta",
          "Cada loja tem valores e saldo. Estoque inicial fica travado após criação; ajustes usam movimentação. Leitura de etiqueta por IA é rascunho.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-produto/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-27",
        "titulo": "Materiais e tratamentos",
        "linha": 2561,
        "ancora": "d-27",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lente → Materiais ou Tratamentos",
          "Nome, opções ativas e seleção na OS; campos adicionais a confirmar",
          "Os dois catálogos fornecem opções ao bloco Lente da OS.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/lentes/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-28",
        "titulo": "Estoque, movimentos e histórico",
        "linha": 2562,
        "ancora": "d-28",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → saldo ou movimentações",
          "Loja, categoria, grife, localização, saldo e motivo da movimentação",
          "O saldo diferencia quantidade disponível e reservas. Histórico preserva origem da entrada, venda, saída e ajuste.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/estoque-e-inventario/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-29",
        "titulo": "Contagem de inventário",
        "linha": 2563,
        "ancora": "d-29",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Inventário → contagem e diferenças",
          "Loja e filtros de contagem, quantidade, diferença e motivo por linha ou em lote",
          "Motivos documentados incluem perda, avaria, furto e erro de cadastro. Conferir aplicação no saldo após finalizar.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/estoque-e-inventario/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-30",
        "titulo": "Fornecedor",
        "linha": 2564,
        "ancora": "d-30",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fornecedores → novo ou edição",
          "Tipo PF/PJ, CPF/CNPJ, nome fantasia e razão social, contato, endereço e seção de integração",
          "Consulta por CNPJ pode sugerir dados; fornecedor precisa existir para a entrada digitada.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/entrada-de-mercadoria/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-31",
        "titulo": "Entrada de mercadoria e XML",
        "linha": 2565,
        "ancora": "d-31",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Compras → Entrada de mercadoria → Nova entrada",
          "Fornecedor, número de NF, data, produto, unidade, quantidade e custo, frete, despesas e observações; arquivo XML e conversão de unidade",
          "Confirmação aumenta o saldo e atualiza custo. XML não encontrado pode abrir cadastro de produto. Entrada pode gerar uma conta a pagar.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/entrada-de-mercadoria/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-32",
        "titulo": "Notas recebidas e manifestação",
        "linha": 2566,
        "ancora": "d-32",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Compras → Notas recebidas",
          "Loja, documento, situação e dados da nota",
          "Consulta e manifestação perante a SEFAZ dependem da configuração fiscal. Relacionar com entrada por XML ou nota recebida.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/notas-recebidas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-33",
        "titulo": "Transferir e receber mercadoria",
        "linha": 2567,
        "ancora": "d-33",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → Transferências",
          "Origem, destino, produto, código de barras, quantidade, observação, recebido e motivo de diferença",
          "Confirmação da saída e do recebimento são passos distintos. Diferença pode registrar perda, avaria ou erro de envio.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/varias-lojas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-34",
        "titulo": "Caixa e movimentações",
        "linha": 2573,
        "ancora": "d-34",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Caixa → abrir, movimentar ou fechar",
          "Caixa da loja, valor inicial, entradas, sangrias, suprimentos, valores conferidos e diferença",
          "Relacionar vendas em dinheiro, saídas e fechamento por loja e sessão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/abrir-e-fechar-caixa/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-35",
        "titulo": "Formas de pagamento",
        "linha": 2574,
        "ancora": "d-35",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Formas de pagamento",
          "Crédito, débito e Pix; taxa, prazo de repasse, primeira parcela, intervalo, antecipação e CNPJ da credenciadora quando fiscal",
          "Projeção líquida alimenta fluxo e DRE. Código de autorização do cartão ajuda a conciliar os lançamentos.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/formas-de-pagamento-e-taxas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-36",
        "titulo": "Crediário e títulos",
        "linha": 2575,
        "ancora": "d-36",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda ou OS → pagamento; Contas a Receber → Títulos",
          "Cliente, valor, parcelas, vencimento, situação, saldo, juros, multa, desconto, forma e data do recebimento",
          "Gera os títulos por parcela. Baixa em lote quita todos pelo saldo integral e deve ser tratada como operação única.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/crediario-e-contas-a-receber/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-37",
        "titulo": "Recebimento em cheque",
        "linha": 2576,
        "ancora": "d-37",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda ou sinal da OS → Cheque",
          "Total, quantidade, titular, CPF/CNPJ, banco, agência, conta e, por cheque, número, depósito e valor",
          "Cada cheque vira título na data de depósito. O formulário sugere datas e divisão de valores.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cheques/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-38",
        "titulo": "Contas financeiras",
        "linha": 2577,
        "ancora": "d-38",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Contas financeiras",
          "Tipo Banco, Adquirente ou Outra; adquirente, loja, saldo inicial, data e conta padrão por forma de pagamento",
          "Data inicial limita o saldo. Forma padrão define a conta de destino de cada recebimento.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/contas-financeiras-e-conciliacao/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-39",
        "titulo": "Conciliação bancária",
        "linha": 2578,
        "ancora": "d-39",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Conciliação",
          "Conta, De, Até, arquivo OFX, lançamentos e possíveis correspondências",
          "Importar OFX redefine o período pela movimentação do arquivo; os pagamentos são relacionados ao extrato.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/contas-financeiras-e-conciliacao/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-40",
        "titulo": "Contas a pagar",
        "linha": 2579,
        "ancora": "d-40",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Nova Conta a Pagar",
          "Fornecedor e categoria necessários; única, parcelada ou recorrente; documento, valor, emissão, vencimento, comprovante e método",
          "Anexo aceita imagem ou PDF, até 10 MB. Pagamento parcial, data, método e valor entram em histórico.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/despesas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-41",
        "titulo": "Fluxo de caixa e DRE",
        "linha": 2580,
        "ancora": "d-41",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Fluxo de caixa ou DRE",
          "Loja, período, realizado e previsto, receitas, custos, despesas e taxas",
          "Forma, taxa e prazo alimentam previsão; baixa de recebíveis e despesas alimenta o realizado.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/fluxo-de-caixa-e-dre/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-42",
        "titulo": "Metas, ranking e Minhas vendas",
        "linha": 2581,
        "ancora": "d-42",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → Metas ou Ranking",
          "Mês, vendedor ou loja, loja específica ou todas, vendas líquidas, bônus, número de vendas e ticket médio",
          "Metas no mesmo mês por vendedor são globais ou por loja. Comissão é visível conforme permissão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/metas-e-ranking/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-43",
        "titulo": "Regras e fechamento de comissões",
        "linha": 2582,
        "ancora": "d-43",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Comissões → regras, campanha ou fechamento",
          "Loja, vendedor, escopo de produto, percentual, valor por unidade, vigência, mês, ajuste e motivo",
          "Campanhas acumulam um valor por item. O mês aberto é estimativa; fechamento e revisão dependem do período encerrado.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/comissoes/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-44",
        "titulo": "Colaboradores e folha",
        "linha": 2583,
        "ancora": "d-44",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Folha → colaborador ou gerar folha",
          "Nome, CPF, cargo, vínculo, loja, login, admissão, salário, benefícios, competência, tipo e data de pagamento",
          "Login vinculado leva comissão à folha. Competência e tipo definem a data padrão do pagamento quando em branco.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/folha-de-pagamento/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-45",
        "titulo": "Configurar nota e certificado",
        "linha": 2584,
        "ancora": "d-45",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Nota fiscal ou Certificado",
          "Loja, CNPJ, inscrição estadual ou isenção, ambiente, arquivo A1, senha e CSC por ambiente",
          "A configuração é por loja e diferencia homologação de produção.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/configurar-nota-fiscal/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-46",
        "titulo": "Emitir NFC-e ou NF-e",
        "linha": 2585,
        "ancora": "d-46",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda → nota fiscal",
          "Venda, tipo de documento, dados fiscais do cliente, produtos, pagamentos e situação",
          "Cliente contribuinte, itens tributários e dados da loja influenciam o tipo ou a validação da emissão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/emitir-nota-fiscal/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-47",
        "titulo": "Cancelar ou corrigir nota",
        "linha": 2586,
        "ancora": "d-47",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nota fiscal → ação correspondente",
          "Nota, motivo, evento e situação",
          "A disponibilidade depende do tipo de documento e da situação fiscal da nota.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/cancelar-nota-fiscal/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-48",
        "titulo": "Contingência e retentativa",
        "linha": 2587,
        "ancora": "d-48",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Emissão fiscal → situação de indisponibilidade",
          "Situação, erro e opções de nova tentativa ou contingência",
          "Diferencia nota pendente de nota autorizada. Validar apenas em ambiente fiscal de teste.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/sefaz-fora-do-ar/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-49",
        "titulo": "Notas emitidas e XML",
        "linha": 2588,
        "ancora": "d-49",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fiscal → notas ou compartilhamento com contador",
          "Loja, período, XML e documentos selecionados",
          "A seleção de loja e período define o pacote. Transferência externa depende de destinatário autorizado.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/enviar-xml-ao-contador/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-50",
        "titulo": "Usuários e permissões",
        "linha": 2594,
        "ancora": "d-50",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Usuários ou funções",
          "Nome, usuário, e-mail, telefone, função, loja, ativo e senha inicial ou alteração",
          "Função e loja determinam as ações. Desativação é uma rotina distinta da mudança de função.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/usuarios-e-permissoes/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-51",
        "titulo": "Configuração e seleção de loja",
        "linha": 2595,
        "ancora": "d-51",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lojas ou seletor no menu",
          "Nome, endereço, CNPJ, dados fiscais e loja ativa",
          "Cada loja separa preços, saldos e caixa. A conta pode ter cadastro unificado e acessos limitados por loja.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/varias-lojas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-52",
        "titulo": "Importação de cadastros e histórico",
        "linha": 2596,
        "ancora": "d-52",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Importar planilha",
          "Arquivo Excel ou CSV, associação de colunas, prévia, problemas e confirmação",
          "O histórico importado fica em consulta; não deve alterar movimentações atuais ou contas abertas.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/importar-planilha/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-53",
        "titulo": "Exportação de dados",
        "linha": 2597,
        "ancora": "d-53",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Exportar dados",
          "Planilhas, colunas, downloads, autor, data, situação, linhas e tamanho",
          "Identificadores vinculam tabelas exportadas. Conferir a disponibilidade por permissão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/exportar-dados/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-54",
        "titulo": "Integrações e automações",
        "linha": 2598,
        "ancora": "d-54",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Integrações",
          "Loja, integração, disponibilidade, estados e dias antes/depois de vencimento por regra",
          "Recursos dependem de loja, serviços contratados e conexão. Prazos documentados para avisos variam de 1 a 30 dias.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/integracoes/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-55",
        "titulo": "Assinatura e cota de IA",
        "linha": 2599,
        "ancora": "d-55",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Assinatura",
          "Plano, lojas, pagamento, vencimento, uso mensal de IA e possibilidade de reativação",
          "Renovação da cota tem ciclo próprio. Cartão para assinar exige e-mail confirmado, segundo o guia.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/assinatura/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-56",
        "titulo": "Caixa de conversas",
        "linha": 2600,
        "ancora": "d-56",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Conversas",
          "Canal, contatos, estado, histórico, respostas prontas, mídia e dados de OS/crediário à vista",
          "Conversa pode ser assumida por atendente. Contexto da ficha e autorização são distintos.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/conversas/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-57",
        "titulo": "Conexão WhatsApp e avisos",
        "linha": 2601,
        "ancora": "d-57",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Integrações ou Conversas → conexão",
          "Loja, QR de conexão, estado e configuração de avisos",
          "Requisitos mudam por recurso. Consentimento do contato condiciona avisos e o código conecta o canal da loja.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/whatsapp/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-58",
        "titulo": "Atendente de IA",
        "linha": 2602,
        "ancora": "d-58",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Conversas → atendente automático",
          "Modo de sugestão ou resposta, regras, fontes, teste e disponibilidade/cota",
          "O modo muda se a resposta é rascunho ou disparo. Pode depender de disponibilidade de agenda, canal e configuração.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/atendente-automatico/)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-59",
        "titulo": "Assistente Lince",
        "linha": 2603,
        "ancora": "d-59",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cabeçalho → Lince",
          "Pergunta, contexto de loja e informações retornadas",
          "Consulta dados da própria ótica ou da Ótica Exemplo conforme o contexto. Validar a leitura e o recorte de permissões na sessão.",
          "[Ajuda do LinceIA](https://www.linceoticas.com.br/ajuda/tirar-duvidas-com-o-lince/)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "**Escopo do teste executado** · A cadeia cliente, receita, OS, venda, estoque e crediário foi confirmada em uma ótica de teste. A primeira tentativa de finalizar a venda permaneceu no formulário. Após conferir que a lista seguia vazia, a nova tentativa com uma observação foi concluída. A causa da primeira tentativa continua sem confirmação.",
        "linha": 2672
      },
      {
        "texto": "**Perfis adicionais e multiunidade** · Conferir as regras de visibilidade com outro usuário de teste e segunda loja habilitada.",
        "linha": 2673
      },
      {
        "texto": "**Variações e integrações** · Rotinas fiscais, envio ao SysOticaLab, WhatsApp, câmera, OCR com arquivo, transferências entre unidades e cenários com cancelamento ou reversão requerem uma sessão específica. Os dados de referência constam na ajuda e nas telas de configuração observadas.",
        "linha": 2674
      },
      {
        "texto": "**Formatos e estados condicionais** · Validações que dependem de outras configurações ou dados ficaram identificadas nas fichas D. A captura é a evidência da parte visível do estado. A tabela reúne também controles observados em trechos com rolagem.",
        "linha": 2675
      }
    ],
    "complementos": [
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "## Campos condicionais e validações descritas",
        "linha": 2605
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Validações da receita",
        "linha": 2607
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-07](#d-07), [D-08](#d-08), [D-09](#d-09). [Receitas do LinceIA](https://www.linceoticas.com.br/ajuda/cadastrar-receita/) · [Medição pelo celular](https://www.linceoticas.com.br/ajuda/medir-dnp-e-altura-pela-foto/).",
        "linha": 2609
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 2611
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 2612
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Esférico | Decimal por longe/perto e OD/OE | Opcional | Validação de ±30,00 e passo de 0,25. A ajuda descreve alerta para módulo acima de 20,00. |",
        "linha": 2613
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Cilíndrico | Decimal por olho | Opcional | Validação de ±15,00 e passo de 0,25. A ajuda descreve alerta para módulo acima de 6,00. |",
        "linha": 2614
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Eixo | Número inteiro por olho | Condicionado ao cilíndrico | 0 a 180. Com cilíndrico informado, o eixo passa a ser de 1 a 180. |",
        "linha": 2615
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Adição | Decimal | Opcional | 0 a +6,00. Recalcula o esférico de perto e copia o cilíndrico. Editar o esférico de perto manualmente limpa a adição. |",
        "linha": 2616
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| DNP | Milímetros por olho | Opcional | Aceita 15 a 80 mm. Valor acima de 45 mm pode exibir Dividir, que distribui entre OD e OE. |",
        "linha": 2617
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Altura | Milímetros por olho | Opcional | Aceita 5 a 60 mm. A medição por câmera sugere altura de longe. |",
        "linha": 2618
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Data da Receita / Data de Validade | Datas | Opcionais | Sem validade, Retornos usa 12 meses a partir do cadastro, conforme o guia. |",
        "linha": 2619
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Nome do Médico / CRM / Observações | Seleção, identificação e texto | Opcionais | O seletor reaproveita médicos já registrados. |",
        "linha": 2620
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Arquivo da receita | Anexo | Opcional | A leitura por IA aceita JPG, PNG, WEBP ou GIF até 5 MB e PDF até 10 MB. O QR para anexar pelo celular vale 10 minutos e uma captura. |",
        "linha": 2621
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Confiança da medição | Estado calculado | Quando usar a câmera | Marca alta, média ou baixa conforme repetibilidade, medidas de referência e modo de captura. Enviar as medidas preenche proposta, que ainda requer revisão. |",
        "linha": 2622
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Envio condicional ao laboratório",
        "linha": 2624
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-13](#d-13), [D-14](#d-14), [D-18](#d-18), [D-19](#d-19), [D-20](#d-20). [SysOticaLab](https://www.linceoticas.com.br/ajuda/integracao-sysoticalab/) · [Nova OS](https://www.linceoticas.com.br/ajuda/criar-ordem-de-servico/).",
        "linha": 2626
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 2628
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 2629
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| É Laboratório / Chave da loja | Alternância e texto protegido | Para ativar a integração | O fornecedor deve ter o papel de laboratório. A chave é específica da loja. |",
        "linha": 2630
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Aro / Ponte / Maior Diagonal / Altura Vertical | Medidas em mm | Necessárias no envio | A diagonal precisa ser maior ou igual ao aro. O envio também verifica esférico e DNP de ao menos um olho. |",
        "linha": 2631
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Tipo de Lente / Lente / Grau da lente | Seleções por olho | Grau aparece quando o catálogo do laboratório trabalha por grau | A adição e o tipo de lente ajudam a sugerir o rascunho. A escolha é revisável. |",
        "linha": 2632
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Serviços / Tipo de armação / Prioridade | Seleções | Dependem do laboratório | A OS pode sugerir montagem e tratamento compatíveis com o catálogo remoto. |",
        "linha": 2633
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Enviar o nome do cliente | Alternância | Opcional | Inclui o nome no pedido enviado para uso no certificado da lente, quando marcado. |",
        "linha": 2634
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 2636
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fluxo | Pré-requisito e origem | Resultado a conferir no destino | Estado do teste |",
        "linha": 2638
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|---|---|",
        "linha": 2639
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Ficha e Nova OS → receita<br>[D-06](#d-06) → [D-07](#d-07) → [D-13](#d-13) | Cliente selecionado e permissão de clientes ou OS. | Comparar campos e persistência da receita ao salvar a OS. Reabrir e reutilizar em outro pedido. | Validado o salvamento pela ficha e o reaproveitamento na OS. |",
        "linha": 2640
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Receita por foto → revisão<br>[D-07](#d-07) → [D-08](#d-08) → [D-55](#d-55) | IA ativa e imagem fictícia de receita. | Registrar campos sugeridos, valores destacados, ação de anexar e persistência após confirmação. | Documentado; requer liberação do recurso e teste isolado. |",
        "linha": 2641
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Armação → medição → receita<br>[D-14](#d-14) → [D-09](#d-09) → [D-07](#d-07) | Campos de aro e ponte, câmera autorizada e recurso liberado. | Verificar as etapas de coleta, conferência de marcações, confiança, discordância entre fotos e retorno de DNP/altura à receita. | Documentado; requer sessão e equipamento autorizados. |",
        "linha": 2642
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| OS → estoque → venda<br>[D-13](#d-13) → [D-28](#d-28) → [D-21](#d-21) → [D-23](#d-23) | Cliente, produto com saldo e permissão, venda criada do pedido. | Comparar reserva, disponibilidade antes e após a venda e depois de cancelamento em registro próprio. Conferir valores do sinal e saldo herdados. | Validado para reserva e baixa após venda. Cancelamento segue a confirmar. |",
        "linha": 2643
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| OS → laboratório<br>[D-18](#d-18) → [D-13](#d-13) → [D-19](#d-19) → [D-20](#d-20) | Fornecedor marcado como laboratório, chave da loja e receita/medidas completas. | Conferir campos que surgem por olho, rascunho, estado remoto e bloqueio de alteração pós-aceite. Usar ambiente de integração do fornecedor. | Documentado; chave e ambiente de teste pendentes. |",
        "linha": 2644
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Produção → prazo → portal<br>[D-13](#d-13) → [D-16](#d-16) → [D-17](#d-17) → [D-21](#d-21) | OS com data prometida e link próprio. | Comparar mudança de etapa, previsão e visibilidade no portal. Verificar que Concluído depende da venda. | Status e conversão validados. Data prometida e portal seguem a confirmar. |",
        "linha": 2645
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Compra por XML → estoque e financeiro<br>[D-30](#d-30) → [D-31](#d-31) → [D-28](#d-28) → [D-40](#d-40) | Fornecedor, XML fictício e correspondência de produto. | Conferir conversão de unidades, custo, saldo e geração da conta a pagar. | Documentado; testar com arquivo de exemplo admitido. |",
        "linha": 2646
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Pagamento → títulos → caixa → DRE<br>[D-21](#d-21) → [D-35](#d-35) → [D-36](#d-36) → [D-37](#d-37) → [D-34](#d-34) → [D-41](#d-41) | Venda dividida, crediário com parcelas ou cheque e taxas parametrizadas. | Comparar vencimentos, repasses, baixa individual e em lote, saldo aberto e realizado. | Títulos em crediário e baixa parcial validados. Repasse e DRE seguem a confirmar. |",
        "linha": 2647
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → cashback, comissão e folha<br>[D-21](#d-21) → [D-24](#d-24) → [D-43](#d-43) → [D-44](#d-44) | Cliente, vendedor ligado a colaborador e regras ativas. | Verificar o crédito e o comprovante. Conferir a origem da comissão no fechamento. | Documentado na ajuda. |",
        "linha": 2648
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Título e agenda → lembretes<br>[D-36](#d-36) → [D-11](#d-11) → [D-54](#d-54) → [D-57](#d-57) | Canal portador de teste conectado, autorização e data de referência. | Comparar a prévia do aviso, registro do motivo e resposta esperada. | Documentado; envio externo depende de ambiente próprio. |",
        "linha": 2649
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Nota fiscal → situação → documentos<br>[D-45](#d-45) → [D-46](#d-46) → [D-48](#d-48) → [D-49](#d-49) | Loja fiscalmente configurada, autorização e ambiente de homologação. | Conferir exigências do cliente, NCM, meio de pagamento e retorno por tipo de nota. | Documentado; homologação pendente. |",
        "linha": 2650
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "### Cenário executado com registros fictícios",
        "linha": 2652
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Dependência | Evidência e resultado observado |",
        "linha": 2654
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|",
        "linha": 2655
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Cliente → ficha → receita | O cadastro com nome foi salvo. A aba Receitas passou de zero a um registro. A grade persistiu os valores de teste por olho. [Cliente](#s-56) · [Formulário de receita](#s-59) · [Receita na ficha](#s-60) |",
        "linha": 2656
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Cliente selecionado → receita reaproveitada na OS | Antes da seleção do cliente o bloco orientava a escolhê-lo. Depois passou a oferecer receita nova e a receita já registrada. A OS ficou vinculada à receita selecionada. [Sem cliente](#s-64) · [Após selecionar](#s-65) · [Receita existente](#s-67) |",
        "linha": 2657
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Aro e ponte → medida calculada | Aro 54 e ponte 18 produziram soma 72. A diagonal de 40 mm exibiu a regra de que precisa ser pelo menos igual ao aro. Após trocar por 58 mm, a OS foi gravada. [Validação](#s-66) · [OS gravada](#s-68) |",
        "linha": 2658
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Produto → reserva → baixa de estoque | O produto começou com cinco unidades. Ao criar a OS com duas, a posição mostrou três disponíveis e duas reservadas, com total físico cinco. A venda baixou as duas reservadas, mantendo três no total. [Cadastro de estoque](#s-62) · [Reserva](#s-69) · [Após venda](#s-79) |",
        "linha": 2659
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Etapa da OS → venda vinculada | Criar Pedido de Venda ficou indisponível em Inicial. A ação foi liberada em Retorno do laboratório. A venda herdou cliente, OS, item e total de R$ 240,00. Ao reabrir, a OS aparecia como Concluído. [Inicial](#s-68) · [Serviço encaminhado](#s-72) · [Retorno](#s-73) · [Nova venda](#s-74) · [Concluído](#s-80) |",
        "linha": 2660
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → crediário → baixa parcial | A venda gerou dois títulos de R$ 120,00, com vencimentos em 31/12/2026 e 31/01/2027. O lançamento fictício de R$ 60,00 na primeira parcela atualizou o saldo para R$ 60,00 e ofereceu recibo. [Crediário](#s-76) · [Venda gravada](#s-77) · [Títulos](#s-78) · [Baixa](#s-97) · [Saldo restante](#s-99) |",
        "linha": 2661
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Conta própria → dados de demonstração | A Ótica Exemplo abriu com indicação de somente visualização. [Painel de exemplo](#s-100) |",
        "linha": 2662
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "O seletor da OS exibiu a receita de teste como sem expiração. No detalhe da ordem, o título da receita exibiu “Expirada”. Na ficha, as receitas continuavam com o indicador Válida. O cenário também deixou quatro ocorrências na ficha após começar com uma receita manual. A classificação com uma data de validade explícita e o ponto em que as ocorrências adicionais surgiram ficaram pendentes de reteste. [Seleção de receita](#s-67) · [OS gravada](#s-68) · [Histórico após o teste](#s-101)",
        "linha": 2664
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "### Divergência entre fontes",
        "linha": 2666
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "A ajuda inclui um guia recente de integração com o SysOticaLab; outros textos sobre PDFs e ordens de serviço descrevem o encaminhamento manual. A verificação deve distinguir geração de PDF, cartão de integração e efetivo envio no laboratório, com indicação da loja, permissão e disponibilidade do recurso. [Integração com o SysOticaLab](https://www.linceoticas.com.br/ajuda/integracao-sysoticalab/) · [Criação de OS](https://www.linceoticas.com.br/ajuda/criar-ordem-de-servico/)",
        "linha": 2668
      }
    ]
  },
  {
    "id": "oculara",
    "nome": "Oculara",
    "fonte": "Sistemas/Analises/oticas/oculara/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Cadastre sua ótica",
        "linha": 18,
        "ancora": "p-01",
        "campos": [
          {
            "rotulo": "Seu nome",
            "tipo": "texto",
            "obrigatorio": "Obrigatório",
            "formato": "Nome da pessoa responsável",
            "linha": 28
          },
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Obrigatório",
            "formato": "Endereço de e-mail",
            "linha": 29
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Obrigatório",
            "formato": "Pelo menos 8 caracteres",
            "linha": 30
          }
        ],
        "acoes": [
          "Criar conta",
          "Entrar",
          "Privacidade",
          "Termos de Uso"
        ],
        "colunas": [],
        "secoes": [
          "Cadastro"
        ],
        "capturas": [
          "capturas/P-01.jpg"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Entrar no Oculara",
        "linha": 36,
        "ancora": "p-02",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Obrigatório",
            "formato": "E-mail da conta",
            "linha": 46
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Obrigatório",
            "formato": "Senha da conta",
            "linha": 47
          }
        ],
        "acoes": [
          "Entrar",
          "Esqueci minha senha",
          "Experimente grátis"
        ],
        "colunas": [],
        "secoes": [
          "Acesso"
        ],
        "capturas": [
          "capturas/P-02.jpg"
        ],
        "secoesLinha": 40,
        "acoesLinha": 42,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-03",
        "titulo": "Recuperar senha",
        "linha": 53,
        "ancora": "p-03",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "email",
            "obrigatorio": "Solicitado para enviar",
            "formato": "E-mail da conta",
            "linha": 63
          }
        ],
        "acoes": [
          "Enviar link",
          "Voltar para o login"
        ],
        "colunas": [],
        "secoes": [
          "Recuperação de acesso"
        ],
        "capturas": [
          "capturas/P-03.jpg"
        ],
        "secoesLinha": 57,
        "acoesLinha": 59,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-04",
        "titulo": "Central de Ajuda",
        "linha": 69,
        "ancora": "p-04",
        "campos": [],
        "acoes": [
          "Abrir guia por assunto",
          "Voltar à lista de artigos"
        ],
        "colunas": [],
        "secoes": [
          "Índice de guias de uso"
        ],
        "capturas": [
          "capturas/P-04.jpg"
        ],
        "secoesLinha": 73,
        "acoesLinha": 75,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-05",
        "titulo": "Planos",
        "linha": 83,
        "ancora": "p-05",
        "campos": [],
        "acoes": [
          "Começar teste grátis",
          "Entrar"
        ],
        "colunas": [],
        "secoes": [
          "Essencial",
          "Profissional",
          "Premium"
        ],
        "capturas": [
          "capturas/P-05.jpg"
        ],
        "secoesLinha": 87,
        "acoesLinha": 89,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-06",
        "titulo": "Apresentação e exemplos",
        "linha": 97,
        "ancora": "p-06",
        "campos": [],
        "acoes": [
          "Ir à seção de exemplo",
          "Ver planos",
          "Começar teste grátis"
        ],
        "colunas": [],
        "secoes": [
          "Dashboard",
          "Ordem de Serviço",
          "Estoque",
          "Financeiro",
          "WhatsApp",
          "Pós-venda",
          "Relatórios"
        ],
        "capturas": [
          "capturas/P-06.jpg"
        ],
        "secoesLinha": 101,
        "acoesLinha": 103,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-07",
        "titulo": "Confirme seu e-mail",
        "linha": 111,
        "ancora": "p-07",
        "campos": [],
        "acoes": [
          "Voltar para o login"
        ],
        "colunas": [],
        "secoes": [
          "Link de confirmação enviado"
        ],
        "capturas": [
          "capturas/P-07.jpg"
        ],
        "secoesLinha": 115,
        "acoesLinha": 117,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Nome da ótica · Configuração inicial",
        "linha": 132,
        "ancora": "s-01",
        "campos": [
          {
            "rotulo": "Nome da ótica*",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · Ótica Visão Clara",
            "linha": 142
          }
        ],
        "acoes": [
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Qual o nome da sua ótica?"
        ],
        "capturas": [
          "capturas/S-01.jpg"
        ],
        "secoesLinha": 136,
        "acoesLinha": 138,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "Dados da ótica · Configuração inicial",
        "linha": 148,
        "ancora": "s-02",
        "campos": [
          {
            "rotulo": "Razão social",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · Visão Clara Comércio de Óculos LTDA",
            "linha": 158
          },
          {
            "rotulo": "CPF ou CNPJ",
            "tipo": "text",
            "obrigatorio": "A confirmar",
            "formato": "Exemplo · 00.000.000/0000-00",
            "linha": 159
          }
        ],
        "acoes": [
          "Voltar",
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Dados da ótica"
        ],
        "capturas": [
          "capturas/S-02.jpg"
        ],
        "secoesLinha": 152,
        "acoesLinha": 154,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Responsável pela ótica · Configuração inicial",
        "linha": 165,
        "ancora": "s-03",
        "campos": [
          {
            "rotulo": "Seu nome*",
            "tipo": "text",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · Ana Paula Ribeiro",
            "linha": 175
          }
        ],
        "acoes": [
          "Voltar",
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Como podemos te chamar?"
        ],
        "capturas": [
          "capturas/S-03.jpg"
        ],
        "secoesLinha": 169,
        "acoesLinha": 171,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-04",
        "titulo": "Telefone · Configuração inicial",
        "linha": 181,
        "ancora": "s-04",
        "campos": [
          {
            "rotulo": "Telefone*",
            "tipo": "tel",
            "obrigatorio": "Indicado como obrigatório",
            "formato": "Exemplo · (31) 98888-1234",
            "linha": 193
          }
        ],
        "acoes": [
          "Voltar",
          "Continuar"
        ],
        "colunas": [],
        "secoes": [
          "Seu telefone"
        ],
        "capturas": [
          "capturas/S-04.jpg"
        ],
        "secoesLinha": 185,
        "acoesLinha": 187,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Painel",
        "linha": 205,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Após configuração da ótica",
          "Vendas de hoje, OS abertas e prontas, atrasos, produtos abaixo do mínimo",
          "O painel reúne vendas, prazos e estoque da unidade. A data prometida alimenta a indicação de atraso.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/01-primeiros-passos.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Balcão",
        "linha": 206,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Balcão",
          "Busca de cliente, armação, lente, tratamento, receita, laboratório, data prometida, total, desconto, entrada, forma, parcelas, saldo e opção de aviso",
          "Cliente → itens → receita → laboratório → pagamento. Aceita lente com armação própria e permite definir a receita depois; o envio ao laboratório depende dela.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/02-atendimento-no-balcao.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Cliente novo no balcão",
        "linha": 207,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Balcão → Cliente novo",
          "Nome necessário; telefone e demais dados complementares",
          "Cria e seleciona o cliente sem sair do atendimento.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/02-atendimento-no-balcao.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Lista de clientes",
        "linha": 208,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes",
          "Busca por nome, apelido, CPF ou telefone",
          "A ficha reúne compras, receitas, OS e comparativo.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/03-clientes-e-receitas.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Novo cliente e ficha",
        "linha": 209,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes → Novo cliente ou ficha",
          "Nome completo obrigatório; CPF, RG, nascimento, endereço, origem do contato, vendedor de preferência, telefones e e-mails repetíveis e autorização de WhatsApp",
          "Nascimento alimenta aniversário no pós-venda; preferência sugere vendedor; consentimento libera contato.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/03-clientes-e-receitas.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-06",
        "titulo": "Listagem de receitas",
        "linha": 210,
        "ancora": "d-06",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Receitas",
          "Filtros Cliente, situação e tipo de lente; colunas Cliente, Tipo, OD / OE, Data e Situação",
          "Classifica validade pela data; vencimento em até 60 dias aparece como próximo.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/03-clientes-e-receitas.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-07",
        "titulo": "Lançar receita",
        "linha": 211,
        "ancora": "d-07",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ficha do cliente ou Balcão",
          "Tipo de lente, data de validade e esférico, cilíndrico, eixo, adição, DNP e altura por olho",
          "Tipos descritos: monofocal, bifocal, multifocal, ocupacional e outros. Sem data, a receita fica disponível no histórico e fora da fila de renovação.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/03-clientes-e-receitas.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-08",
        "titulo": "Agenda",
        "linha": 212,
        "ancora": "d-08",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agenda",
          "Dia, lista de compromissos e resultado por linha",
          "Atendeu, Não veio e Cancelar. Os dois últimos liberam o horário, com históricos distintos.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/12-agenda-e-comparativo.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-09",
        "titulo": "Marcar horário",
        "linha": 213,
        "ancora": "d-09",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agenda → Marcar horário",
          "Quem vem, telefone, tipo de compromisso, dia, hora, duração, profissional e observação",
          "Nome livre quando ainda não há cliente. Bloqueia sobreposição para o mesmo profissional; agenda a partir do plano Profissional.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/12-agenda-e-comparativo.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-10",
        "titulo": "Montar comparativo",
        "linha": 214,
        "ancora": "d-10",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cliente → Comparativo",
          "Armação e preço, observação geral, lente de catálogo, nome de apresentação, benefício, preço da lente, montagem e adicional por opção",
          "Exige duas a quatro opções com preços finais distintos; reaproveita o benefício do produto.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/12-agenda-e-comparativo.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-11",
        "titulo": "Apresentação do comparativo",
        "linha": 215,
        "ancora": "d-11",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cliente → Comparativo → opções",
          "Nome, benefício, preço final, selo de menor preço e opção escolhida",
          "Escolher esta grava a conversão da opção no relatório de ofertas.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/12-agenda-e-comparativo.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-12",
        "titulo": "Ordens de Serviço",
        "linha": 221,
        "ancora": "d-12",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Ordens de Serviço",
          "Busca por número; situação; Só atrasadas; colunas OS, Situação, Laboratório, Prometida, Total e Saldo",
          "Atraso usa a data prometida de OS ainda não entregue.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-13",
        "titulo": "Kanban de Produção",
        "linha": 222,
        "ancora": "d-13",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Kanban de Produção",
          "Cartão da OS e colunas Orçamento, Aguardando envio, Enviado ao laboratório, Em produção, Pronto para retirada e Entregue",
          "Movimentação por arraste ou detalhe; alterações ficam no histórico.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-14",
        "titulo": "Detalhe da OS",
        "linha": 223,
        "ancora": "d-14",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Ordens de Serviço → abrir",
          "Receita, laboratório, data prometida, total, saldo, histórico, conferência e garantia",
          "Total é agregado dos itens; saldo deriva dos pagamentos; cancelamento mantém a trilha dos valores recebidos.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-15",
        "titulo": "Conferir o par",
        "linha": 224,
        "ancora": "d-15",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Detalhe da OS → Conferência do par",
          "Por OD e OE: esférico, cilíndrico, eixo, adição, DNP e altura medidos; grade Campo, Receita e Medido; observação",
          "Compara medidas com a receita. Aprovar libera para retirada; reprovar exige observação e registra retorno ao laboratório.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-16",
        "titulo": "Laboratórios",
        "linha": 225,
        "ancora": "d-16",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Laboratórios",
          "Seleção de laboratório no Balcão e destino da OS; demais campos do cadastro não discriminados no guia",
          "Cadastre o laboratório para poder selecioná-lo antes do envio da OS.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/01-primeiros-passos.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-17",
        "titulo": "Garantias",
        "linha": 226,
        "ancora": "d-17",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Garantias",
          "Nome, tipo, prazo em dias, cobertura e orientação para o cliente",
          "Cobertura de armação, lente, tratamento ou par. O tipo orienta atendimento por adaptação, defeito, tratamento, mudança de grau ou outro.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-18",
        "titulo": "Acionar e fechar garantia",
        "linha": 227,
        "ancora": "d-18",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Detalhe da OS → Garantia",
          "Relato do cliente, resolução, custo para a ótica e aviso de prazo",
          "Exibe aviso de prazo vencido e mantém a abertura para análise da exceção.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-19",
        "titulo": "Orçamentos",
        "linha": 228,
        "ancora": "d-19",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produção → Orçamentos",
          "Validade e itens do orçamento; demais campos a confirmar",
          "Orçamento separado da OS. A criação do orçamento deixa estoque, crediário e faturamento do convênio intactos.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/04-ordens-de-servico.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-20",
        "titulo": "Vendas",
        "linha": 229,
        "ancora": "d-20",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas",
          "Lista com coluna Saldo e filtro Com saldo em aberto",
          "A lista distingue vendas que aguardam recebimento.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/05-vendas-e-caixa.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-21",
        "titulo": "Nova venda",
        "linha": 230,
        "ancora": "d-21",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → Nova venda",
          "Cliente, produtos, desconto, recebido agora e total",
          "Produto por nome, SKU ou código de barras. Cliente pode ficar como Consumidor; mercadoria baixa na finalização e pagamento segue para caixa aberto.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/05-vendas-e-caixa.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-22",
        "titulo": "Devolver itens",
        "linha": 231,
        "ancora": "d-22",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Detalhe da venda → Devoluções",
          "Itens selecionados e motivo",
          "Devolve ao estoque apenas os itens marcados.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/05-vendas-e-caixa.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-23",
        "titulo": "Cancelar venda",
        "linha": 232,
        "ancora": "d-23",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Detalhe da venda → cancelamento",
          "Motivo",
          "Cancela a operação inteira; é fluxo distinto da devolução parcial.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/05-vendas-e-caixa.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-24",
        "titulo": "Novo produto e variantes",
        "linha": 238,
        "ancora": "d-24",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produtos → Novo produto",
          "Nome e preço de venda necessários; categoria, grife, modelo, fornecedor, custo, SKU, cor, tamanho, código de barras, estoque mínimo, lente, ponte, haste, material, descrição, benefício, NCM, origem e situação tributária",
          "Cada variante tem SKU e saldo; Bipar lê código, mínimo alimenta alerta, custo alimenta margem e benefício é reutilizado no comparativo.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/06-produtos-e-estoque.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-25",
        "titulo": "Fornecedores",
        "linha": 239,
        "ancora": "d-25",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produtos → Fornecedores",
          "Nome do fornecedor usado na importação; cadastro completo a confirmar",
          "Fornecedor cadastrado pode ser associado à planilha e à entrada de mercadoria.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/01-primeiros-passos.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-26",
        "titulo": "Importar produtos",
        "linha": 240,
        "ancora": "d-26",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Produtos → importação",
          "Arquivo Excel e modelo da planilha; nome do fornecedor é cotejado com o cadastro",
          "A importação cria produtos com saldo inicial zero; fornecedor desconhecido fica sem associação.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/06-produtos-e-estoque.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-27",
        "titulo": "Estoque e histórico",
        "linha": 241,
        "ancora": "d-27",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque",
          "Busca por nome, SKU ou cor; colunas Produto, SKU, Saldo e Mínimo; histórico de movimentações",
          "Somente o estoque da unidade atende o balcão; o saldo resulta das movimentações.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/06-produtos-e-estoque.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-28",
        "titulo": "Movimentar estoque",
        "linha": 242,
        "ancora": "d-28",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → Entrada, Saída ou Ajuste",
          "Quantidade; na entrada, fornecedor, custo unitário e opção de atualizar custo; no ajuste, quantidade contada",
          "Ajuste calcula diferença. Atualização de custo afeta vendas futuras; a venda guarda o custo vigente.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/06-produtos-e-estoque.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-29",
        "titulo": "Transferir entre unidades",
        "linha": 243,
        "ancora": "d-29",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → Transferir para outra loja",
          "Loja de destino e quantidade",
          "Premium; gera saída e entrada vinculadas e anota ambas no histórico.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/06-produtos-e-estoque.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-30",
        "titulo": "Sessão de caixa",
        "linha": 249,
        "ancora": "d-30",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Caixa → Abrir caixa, Suprimento, Sangria ou Fechar caixa",
          "Troco inicial; valor e motivo nas entradas e saídas avulsas; dinheiro contado, esperado e diferença no fechamento",
          "Cada unidade tem sessão própria. Entradas de vendas, OS e recebimentos em dinheiro convergem no caixa que estava aberto.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/05-vendas-e-caixa.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-31",
        "titulo": "Financeiro",
        "linha": 250,
        "ancora": "d-31",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro",
          "Período de 7, 30 ou 90 dias, recebido, a receber, vencido, formas usadas, entradas por dia e forma de pagamento",
          "Período altera recebimentos e gráfico; saldo e vencidos continuam abrangendo a carteira aberta.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/07-financeiro.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-32",
        "titulo": "Contas a receber e histórico",
        "linha": 251,
        "ancora": "d-32",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Contas a receber ou Histórico",
          "Saldo consolidado por OS, venda, parcela ou convênio; linhas de recebimento",
          "Mesma fonte de saldo da venda e OS; pagamentos parciais ficam no histórico.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/07-financeiro.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-33",
        "titulo": "Registrar recebimento",
        "linha": 252,
        "ancora": "d-33",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro ou detalhe da OS",
          "OS ou venda em aberto, valor e forma",
          "Atualiza o saldo e a sessão de caixa aplicável; um pagamento em duas formas usa dois lançamentos.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/07-financeiro.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-34",
        "titulo": "Contas a pagar",
        "linha": 253,
        "ancora": "d-34",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Contas a pagar → Nova conta",
          "Descrição, valor, categoria, vencimento, competência, fornecedor, loja, observação; indicadores de vencimento e valores pagos",
          "Pagar, Editar, Excluir. Competência alimenta DRE; loja em branco representa custo comum às unidades.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/07-financeiro.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-35",
        "titulo": "Crediário e carnê",
        "linha": 254,
        "ancora": "d-35",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda ou OS → Crediário",
          "Valor a parcelar, plano de parcelas e vencimentos; carnê e saldo das parcelas",
          "Gera contas a receber por parcela. A baixa retroalimenta o saldo e o histórico.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/10-crediario-e-convenio.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-36",
        "titulo": "Convênio e faturamento",
        "linha": 255,
        "ancora": "d-36",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Financeiro → Convênios",
          "Convênio, participação do cliente e do convênio, lote de faturamento e pagamentos",
          "A parte do convênio fica a receber até a baixa; o orçamento ainda não entra no faturamento.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/10-crediario-e-convenio.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-37",
        "titulo": "Configuração fiscal",
        "linha": 256,
        "ancora": "d-37",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Fiscal",
          "Certificado A1, senha, ambiente de emissão, dados fiscais da loja, CSC e ID do token para NFC-e",
          "Depende de plano e configuração fiscal. Os produtos precisam de NCM, origem e situação tributária.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/11-nota-fiscal.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-38",
        "titulo": "Emitir nota da venda",
        "linha": 257,
        "ancora": "d-38",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda → Nota fiscal",
          "Tipo de documento NFC-e ou NF-e, situação e mensagem de erro",
          "Emissão parte da venda. O estado pode ser pendente, processando, autorizada, cancelada ou erro.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/11-nota-fiscal.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-39",
        "titulo": "Documentos fiscais e cancelamento",
        "linha": 258,
        "ancora": "d-39",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fiscal → Documentos ou nota emitida",
          "Tipo, situação, XML, espelho e justificativa no cancelamento",
          "Justificativa e prazo são controles do cancelamento. Exportação de documentos é consulta.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/11-nota-fiscal.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-40",
        "titulo": "Pós-venda",
        "linha": 264,
        "ancora": "d-40",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Pós-venda",
          "Motivo por cliente/OS e janelas de óculos pronto, retirada pendente, pós-entrega, satisfação, receita vencendo, aniversário, recompra e inatividade",
          "Avisar, Resolvi, Adiar, Dispensar e Sugerir campanha. Fila depende das datas da OS, receita, nascimento e compra.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/08-pos-venda-e-whatsapp.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-41",
        "titulo": "WhatsApp e modelos",
        "linha": 265,
        "ancora": "d-41",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "WhatsApp → Modelos ou ação Avisar",
          "Motivo, modelo, texto sugerido e revisão; autorização no cliente",
          "A ausência de consentimento impede o envio. Revisão precede o disparo.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/08-pos-venda-e-whatsapp.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-42",
        "titulo": "Relatórios",
        "linha": 266,
        "ancora": "d-42",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Relatórios",
          "Período, tipo de relatório, indicadores e exportação CSV",
          "Vendas, OS, produtos vendidos, estoque e clientes; relatórios avançados incluem ticket, margem, inadimplência, performance, comissão, DRE, ofertas e comparação de períodos.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/13-relatorios.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-43",
        "titulo": "Margem, DRE e auditoria",
        "linha": 267,
        "ancora": "d-43",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Relatórios → relatório selecionado",
          "Custo histórico, receitas, despesas por competência, oferta escolhida; auditoria de exportação",
          "Margem depende do custo disponível; DRE usa competência; a opção escolhida no comparativo fornece o desfecho.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/13-relatorios.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-44",
        "titulo": "Dados da ótica e unidades",
        "linha": 268,
        "ancora": "d-44",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Dados da ótica ou Unidades",
          "Razão social, CNPJ, endereço, telefone; seleção de matriz ou filial; demais campos a confirmar",
          "Dados da ótica entram em documentos. A unidade separa estoque e caixa.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/01-primeiros-passos.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-45",
        "titulo": "Funcionários e usuários",
        "linha": 269,
        "ancora": "d-45",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Funcionários ou Usuários",
          "Pessoa, papel, unidades e situação em Usuários; identificação do funcionário de venda",
          "Funcionário atribui venda e OS; usuário concede acesso. Desativação preserva histórico.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/09-usuarios-e-assinatura.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-46",
        "titulo": "Permissões e segundo fator",
        "linha": 270,
        "ancora": "d-46",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Permissões ou menu da conta → Segundo fator",
          "Papel, permissões e código de autenticação de seis dígitos do segundo fator",
          "Permissão pode ocultar uma tela; plano pode mostrar um convite de upgrade. O gestor pode exigir segundo fator para a equipe.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/09-usuarios-e-assinatura.html)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-47",
        "titulo": "Assinatura",
        "linha": 271,
        "ancora": "d-47",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Assinatura",
          "Plano atual, limites, espaço, valor, vencimento, pagamento e documento para cobrança",
          "Teto limita cadastros novos. Atraso pode colocar a conta em leitura até regularização, mantendo consulta e exportação.",
          "[Ajuda do Oculara](https://ajuda.oculara.com.br/09-usuarios-e-assinatura.html)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "**Telefone do teste** · A configuração chegou ao quarto de cinco passos. A ativação do painel depende do preenchimento do telefone com DDD e da conclusão das etapas seguintes. Foi solicitada autorização específica para o número cadastrado no projeto. [Etapa de telefone](#s-04)",
        "linha": 320
      },
      {
        "texto": "**Campos operacionais e efeitos** · Conferir menus, limites do plano, permissões, campos condicionais e as mudanças nas etapas do balcão, produção, estoque, caixa e pós-venda em sessão de teste.",
        "linha": 321
      },
      {
        "texto": "**Integrações** · Fiscal, WhatsApp e demais efeitos externos dependem de ambiente de teste e configuração do fornecedor.",
        "linha": 322
      }
    ],
    "complementos": [
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "## Campos condicionais e validações descritas",
        "linha": 273
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Balcão e conferência óptica",
        "linha": 275
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-02](#d-02), [D-07](#d-07), [D-15](#d-15). [Balcão](https://ajuda.oculara.com.br/02-atendimento-no-balcao.html) · [Receitas](https://ajuda.oculara.com.br/03-clientes-e-receitas.html) · [OS](https://ajuda.oculara.com.br/04-ordens-de-servico.html).",
        "linha": 277
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 279
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 280
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Cliente | Busca, seleção e cadastro | Inicia a composição da OS | A seleção abre a etapa de itens. Novo cliente pede nome. |",
        "linha": 281
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Armação / Lente | Seletores de produto | Pode usar apenas um dos itens | Busca por nome, SKU ou código de barras na armação. O catálogo é recortado pelo saldo da unidade. |",
        "linha": 282
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Tipo de lente | Seleção | A confirmar na interface | Monofocal, bifocal, multifocal, ocupacional ou outros. |",
        "linha": 283
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Esférico / Cilíndrico / Eixo / Adição / DNP / Altura | Números por OD e OE | Receita necessária para o envio | No cadastro, separar valores por olho. Na conferência, comparar com a leitura informada e mostrar divergências. |",
        "linha": 284
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Definir depois | Ação | Opcional na abertura | Deixa a OS aguardando a receita para o envio. |",
        "linha": 285
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Fica pronto em | Data | A confirmar na interface | A sugestão usa o prazo configurado. A data escolhida alimenta a promessa e os atrasos. |",
        "linha": 286
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Desconto / Entrada / Forma / Parcelas | Valor e seleções | De acordo com o pagamento | Desconto rateado nos itens. A entrada pode ser zero. O saldo é derivado do total e do que foi pago. |",
        "linha": 287
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Observação da conferência | Texto | Necessário ao reprovar | No retorno do laboratório, a reprovação guarda a observação e abre o retrabalho. |",
        "linha": 288
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Crediário, estoque e conversão",
        "linha": 290
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-24](#d-24), [D-29](#d-29), [D-35](#d-35), [D-36](#d-36). [Crediário e convênio](https://ajuda.oculara.com.br/10-crediario-e-convenio.html) · [Produtos e estoque](https://ajuda.oculara.com.br/06-produtos-e-estoque.html).",
        "linha": 292
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 294
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 295
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Número de parcelas / Vencimento da primeira | Número e data | Para montar o carnê | O cálculo usa o saldo após a entrada. O valor da parcela vem sugerido. |",
        "linha": 296
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Forma de recebimento | Seleção | Ao receber parcela | A parcela passa a paga. O QR de Pix do carnê exige baixa manual no Oculara. |",
        "linha": 297
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Motivo | Texto | Necessário ao desfazer carnê | A alteração remove o parcelamento anterior e preserva os recebimentos já registrados. |",
        "linha": 298
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Participação do convênio | Valor | Se a venda ou OS usar convênio | A parte atribuída vira faturamento pendente do convênio. A diferença continua ligada ao cliente. |",
        "linha": 299
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Custo unitário / Atualizar o custo | Valor e opção | Na entrada de mercadoria | Custo alterado vale para vendas futuras. O custo antigo permanece associado às vendas feitas. |",
        "linha": 300
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Loja de destino / Quantidade | Seleção e número | Na transferência | Exige multiunidade. Relaciona movimentações de origem e destino. |",
        "linha": 301
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 303
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fluxo | Pré-requisito e origem | Resultado a conferir no destino | Estado do teste |",
        "linha": 305
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|---|---|",
        "linha": 306
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Cliente → receita → OS<br>[D-05](#d-05) → [D-07](#d-07) → [D-02](#d-02) → [D-14](#d-14) | Cliente selecionado e produto disponível na unidade. A receita pode ser escolhida ou lançada no Balcão. | Conferir a ficha do cliente e a OS. Em “Definir depois”, testar se a criação é aceita e a saída para laboratório é bloqueada até lançar o grau. | Documentado na ajuda. |",
        "linha": 307
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Balcão → caixa → contas a receber<br>[D-02](#d-02) → [D-30](#d-30) → [D-32](#d-32) → [D-33](#d-33) | OS com entrada parcial e caixa aberto na unidade. | Conferir a entrada no caixa e o saldo no Financeiro. Lançar uma parcela de teste e comparar saldo e histórico nos dois pontos. | Documentado na ajuda. |",
        "linha": 308
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| OS → envio → conferência → retirada<br>[D-13](#d-13) → [D-14](#d-14) → [D-15](#d-15) → [D-27](#d-27) → [D-40](#d-40) | OS com receita e laboratório. | Comparar o estoque no envio e na retirada. Reprovar uma conferência fictícia com observação e conferir o retorno; aprovar em seguida com novo resultado de teste. | Documentado na ajuda. |",
        "linha": 309
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda direta → devolução<br>[D-21](#d-21) → [D-22](#d-22) → [D-23](#d-23) → [D-27](#d-27) | Venda fictícia finalizada com pelo menos dois itens. | Devolver só um item e conferir quantidade e histórico. Usar outro registro para o cenário de cancelamento total. | Documentado na ajuda. |",
        "linha": 310
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Estoque entre unidades<br>[D-29](#d-29) → [D-27](#d-27) → [D-02](#d-02) | Duas unidades no teste, variante com saldo na origem e permissão de transferência. | Verificar saída, entrada e histórico nas duas lojas. No Balcão, conferir o efeito da unidade selecionada. | Documentado na ajuda; depende do Premium. |",
        "linha": 311
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Receita e OS → pós-venda<br>[D-07](#d-07) → [D-14](#d-14) → [D-40](#d-40) → [D-41](#d-41) | Receita perto de vencer ou OS pronta ou entregue, com e sem consentimento. | Validar o motivo, a janela de seleção e a liberação do modelo. Conferir a prévia da mensagem antes de qualquer envio. | Documentado na ajuda; disparo depende de ambiente de teste. |",
        "linha": 312
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Comparativo → relatório de ofertas<br>[D-24](#d-24) → [D-10](#d-10) → [D-11](#d-11) → [D-43](#d-43) | Lentes cadastradas e duas opções com totais distintos, usando o benefício do produto. | Marcar a opção escolhida e verificar oferta e conversão. Repetir com valores iguais para identificar a validação. | Documentado na ajuda. |",
        "linha": 313
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → crediário ou convênio<br>[D-21](#d-21) → [D-14](#d-14) → [D-35](#d-35) → [D-36](#d-36) → [D-32](#d-32) | Cliente identificado e modalidade habilitada. | Conferir parcelas, vencimentos, parte de cada pagador, baixas e vínculo com a venda ou OS. | Documentado na ajuda. |",
        "linha": 314
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Custo e competência → margem e DRE<br>[D-24](#d-24) → [D-34](#d-34) → [D-43](#d-43) | Produto com custo na venda e despesa com competência diferente da data de pagamento. | Conferir que o custo usado é o da venda e que a despesa é agrupada pela competência. | Documentado na ajuda. |",
        "linha": 315
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → fiscal<br>[D-21](#d-21) → [D-37](#d-37) → [D-38](#d-38) → [D-39](#d-39) | Plano compatível, ambiente de homologação, dados fiscais e produto com NCM. | Comparar validação, tipo de documento, situação, XML e justificativa de cancelamento. | Pendente de plano, configuração e ambiente de homologação. |",
        "linha": 316
      }
    ]
  },
  {
    "id": "optichub",
    "nome": "OpticHub",
    "fonte": "Sistemas/Analises/oticas/optichub/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Apresentação comercial",
        "linha": 18,
        "ancora": "p-01",
        "campos": [],
        "acoes": [
          "Começar gratuitamente",
          "Ver demonstração",
          "Consultar recursos",
          "Consultar preços"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 22,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Recursos",
        "linha": 28,
        "ancora": "p-02",
        "campos": [],
        "acoes": [
          "Começar teste",
          "Consultar contato"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 32,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-03",
        "titulo": "Preços e planos",
        "linha": 38,
        "ancora": "p-03",
        "campos": [],
        "acoes": [
          "Começar Grátis",
          "Testar 60 dias grátis",
          "Falar com especialista",
          "Comparar planos"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 42,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-04",
        "titulo": "Criar Conta",
        "linha": 48,
        "ancora": "p-04",
        "campos": [
          {
            "rotulo": "Seu Nome Completo",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 58
          },
          {
            "rotulo": "Seu Email",
            "tipo": "e-mail",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 59
          },
          {
            "rotulo": "Nome da Sua Ótica",
            "tipo": "texto",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 60
          },
          {
            "rotulo": "Telefone (Opcional)",
            "tipo": "telefone",
            "obrigatorio": "Não indicada",
            "formato": "Opcional indicado",
            "linha": 61
          },
          {
            "rotulo": "Escolha seu Plano",
            "tipo": "seleção",
            "obrigatorio": "Não indicada",
            "formato": "Básico / Premium 250 / Profissional / Premium",
            "linha": 62
          },
          {
            "rotulo": "Senha",
            "tipo": "senha",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "Mínimo 8 caracteres",
            "linha": 63
          },
          {
            "rotulo": "Confirmar Senha",
            "tipo": "senha",
            "obrigatorio": "Indicada como obrigatória",
            "formato": "—",
            "linha": 64
          },
          {
            "rotulo": "Li e aceito os Termos de Serviço e o Contrato de Prestação de Serviços",
            "tipo": "checkbox",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 65
          }
        ],
        "acoes": [
          "Criar Conta e Começar Teste Grátis",
          "Fazer login",
          "Termos de Serviço",
          "Contrato de Prestação de Serviços"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 52,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-05",
        "titulo": "Acesse sua conta",
        "linha": 69,
        "ancora": "p-05",
        "campos": [
          {
            "rotulo": "Email",
            "tipo": "e-mail",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 79
          },
          {
            "rotulo": "Senha",
            "tipo": "senha",
            "obrigatorio": "Não indicada",
            "formato": "—",
            "linha": 80
          }
        ],
        "acoes": [
          "Entrar",
          "Esqueceu a senha?",
          "Cadastre-se gratuitamente"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 73,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-06",
        "titulo": "Esqueceu a senha? · 404",
        "linha": 84,
        "ancora": "p-06",
        "campos": [],
        "acoes": [
          "Voltar ao Início"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 88,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Clientes / CRM",
        "linha": 96,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico de compras e receitas, múltiplos e-mails/telefones e QR Code. A interface interna e a distinção dos campos por plano ficam pendentes.",
          "[Recursos](https://optichub.com.br/recursos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Receitas e ordem de serviço",
        "linha": 97,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "A oferta lista receita digitalizada e OS específica para ótica. Campos por olho, permissões, etapas e validação de status precisam de sessão ativa.",
          "[Planos](https://optichub.com.br/precos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Vendas e PDV",
        "linha": 98,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "PDV, carnês, formas de pagamento e comissão. Dependências com OS, caixa e emissão fiscal exigem conferência funcional.",
          "[Recursos](https://optichub.com.br/recursos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Produtos, estoque e inventário",
        "linha": 99,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Entrada com política de custo/preço, contagem física, ajustes transacionais, alertas de mínimo, categorias, marcas, NCM e CEST.",
          "[Recursos](https://optichub.com.br/recursos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Financeiro e relatórios",
        "linha": 100,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Contas a pagar recorrentes, fechamento de caixa, relatórios e painéis. Documentos, filtros e ações só podem ser conferidos na conta ativa.",
          "[Recursos](https://optichub.com.br/recursos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-06",
        "titulo": "Usuários, lojas e permissão",
        "linha": 101,
        "ancora": "d-06",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "A oferta descreve múltiplos usuários/lojas e controle de acesso em planos selecionados.",
          "[Planos](https://optichub.com.br/precos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-07",
        "titulo": "Emissão fiscal e API",
        "linha": 102,
        "ancora": "d-07",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "NF-e/NFC-e e API indicadas para plano Premium. Certificado, empresa e regras de homologação não foram inspecionados.",
          "[Planos](https://optichub.com.br/precos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-08",
        "titulo": "Marketing e WhatsApp",
        "linha": 103,
        "ancora": "d-08",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "A oferta lista Instagram Analytics, geração de conteúdo, resposta a avaliações e mensagens/lembretes. Os vínculos a canais e as autorizações de integração permanecem pendentes.",
          "[Recursos](https://optichub.com.br/recursos)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "Sem sessão ativa, o inventário cobre telas públicas. Recursos internos ficam identificados como documentação oficial.",
        "linha": 115
      },
      {
        "texto": "Aceite do contrato, criação da conta e envio externo não foram executados. A duração efetiva do teste fica pendente de confirmação após a ativação.",
        "linha": 116
      },
      {
        "texto": "A proposta comercial inclui planos e meios de contato diferentes conforme a página. O relato preserva os dois valores de duração observados.",
        "linha": 117
      }
    ],
    "complementos": [
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 105
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Cadastro → escolha de plano → aceite → ativação.** Nome, e-mail, nome da ótica, senha e confirmação aparecem como obrigatórios no formulário inicial. Telefone é explicitamente opcional nessa etapa. A conta depende do aceite contratual. Os passos pós-cadastro não foram observados.",
        "linha": 107
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Cliente → receita → OS → venda, estoque e financeiro.** A oferta lista os módulos necessários. Sequência, baixa, valor residual e vinculação da receita são itens a verificar na conta ativa.",
        "linha": 109
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "- **Receita e CRM → lembretes / WhatsApp.** O fornecedor anuncia lembretes de receitas vencidas e mensagens. Plano, canal e seleção de destinatários precisam de confirmação no painel.",
        "linha": 111
      }
    ]
  },
  {
    "id": "ssotica",
    "nome": "SSÓtica",
    "fonte": "Sistemas/Analises/oticas/ssotica/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Crie sua conta gratuita no ssOtica",
        "linha": 19,
        "ancora": "p-01",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "texto",
            "obrigatorio": "Obrigatório",
            "formato": "Seu nome",
            "linha": 27
          },
          {
            "rotulo": "Email",
            "tipo": "e-mail",
            "obrigatorio": "Obrigatório",
            "formato": "O formulário informa que será usado para acessar o sistema.",
            "linha": 28
          },
          {
            "rotulo": "Senha",
            "tipo": "senha",
            "obrigatorio": "Obrigatório",
            "formato": "Senha ocultada no campo. Regras de tamanho e composição pendentes de verificação.",
            "linha": 29
          },
          {
            "rotulo": "Nome da ótica",
            "tipo": "texto",
            "obrigatorio": "Obrigatório",
            "formato": "Nome da sua ótica",
            "linha": 30
          },
          {
            "rotulo": "Telefone / Whatsapp",
            "tipo": "telefone",
            "obrigatorio": "Sem indicação no formulário inicial",
            "formato": "DDD + Número. Validação após o envio pendente.",
            "linha": 31
          },
          {
            "rotulo": "Cargo",
            "tipo": "seleção",
            "obrigatorio": "Sem indicação no formulário inicial",
            "formato": "Sócio / Proprietário (inicial), Diretor / Presidente, Gerente, Técnico, Consultor, Vendedor, Estudante e Outro.",
            "linha": 32
          }
        ],
        "acoes": [
          "Iniciar meu teste gratuito"
        ],
        "colunas": [],
        "secoes": [],
        "capturas": [],
        "acoesLinha": 23,
        "evidencia": "Observado na interface",
        "rota": "assinaturas"
      },
      {
        "id": "S-01",
        "titulo": "Painel de Informações",
        "linha": 9,
        "ancora": "s-01",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "painel",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas acumuladas, total do mês anterior, períodos atual e anterior, percentual e referência de meta, contas a pagar e a receber em aberto, situação do contas a receber, aniversariantes da semana, pós-vendas do dia, receitas vencidas, O.S. a entregar, produtos vencidos e a vencer, produtos abaixo do estoque mínimo.",
          "Comparar mês anterior, mesmo mês do ano anterior e últimos 12 meses. Abrir situações do contas a receber e listagem de produtos por validade."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-02",
        "titulo": "Cabeçalho e menu",
        "linha": 10,
        "ancora": "s-02",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "notificacoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa ativa, indicador de dias da avaliação, notificações, perfil, menu lateral, aviso de política de senha e atalho de suporte remoto.",
          "Navegar pelos módulos, abrir a empresa ativa, alternar a largura do menu, abrir ajuda e chat ou sair."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-03",
        "titulo": "Central de Ajuda",
        "linha": 11,
        "ancora": "s-03",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "base-conhecimento",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, base de conhecimento, perguntas frequentes, requisitos, parcerias, vídeos, materiais gratuitos e novidades.",
          "Acesso a conteúdo oficial a partir da sessão."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-04",
        "titulo": "Ganhe uma Mensalidade",
        "linha": 12,
        "ancora": "s-04",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "indicacoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Formulário incorporado. Nome do colaborador responsável e CNPJ da loja nas perguntas iniciais.",
          "Avançar e voltar no questionário. A indicação ficou em leitura."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-05",
        "titulo": "Clientes → lista, busca e exportação",
        "linha": 18,
        "ancora": "s-05",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, situação de atividade, período, cidade, opção de filtro e termo de busca. Novo Cliente, Importar Clientes, Buscar, Exportar Clientes e Exportar Receitas. Resumo na linha com loja de cadastro, data e contadores de venda, O.S., receita e crediário."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-06",
        "titulo": "Clientes → Importar Clientes",
        "linha": 19,
        "ancora": "s-06",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "importacao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Controle de importação e baixar planilha modelo."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-07",
        "titulo": "Novo Cliente → pessoa física",
        "linha": 20,
        "ancora": "s-07",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tipo de pessoa, cadastrado em, nome, apelido, CPF, RG, data de nascimento, inscrição estadual, inscrição municipal, Suframa. CEP, cidade, bairro, endereço, número e complemento. Nome do pai, nome da mãe, responsável e grau de parentesco. Profissão, origem do cliente, código externo, acréscimo/desconto padrão, sexo, renda familiar, escolaridade, vendedor de preferência e observação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-08",
        "titulo": "Novo Cliente → pessoa jurídica",
        "linha": 21,
        "ancora": "s-08",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tipo, cadastrado em, razão social, fantasia, CNPJ, responsável legal, inscrições estadual e municipal, Suframa e o bloco de endereço. A troca de tipo muda os rótulos e os campos de identificação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-09",
        "titulo": "Novo Cliente → Novo Telefone",
        "linha": 22,
        "ancora": "s-09",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Identificação, DDI, número, principal, habilitar SMS, habilitar WhatsApp e permitir contato por telefone. A opção SMS apareceu bloqueada no estado inicial observado."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-10",
        "titulo": "Novo Cliente → Novo E-mail",
        "linha": 23,
        "ancora": "s-10",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Identificação, endereço de e-mail, principal e permitir contato por e-mail."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-11",
        "titulo": "Novo Cliente → Nova Referência",
        "linha": 24,
        "ancora": "s-11",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Linha adicionável para referência de contato. As opções específicas de preenchimento dessa linha ficaram pendentes."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-12",
        "titulo": "Cadastro de cliente → limite de crédito",
        "linha": 25,
        "ancora": "s-12",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Aplicar mesmo valor de limite, limite de crédito por loja, valor em aberto, disponível e situação do crédito. A ação Aplicar propaga o valor comum aos registros da grade."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-13",
        "titulo": "Ficha do cliente",
        "linha": 26,
        "ancora": "s-13",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dados pessoais e comerciais, loja de cadastro, tempo como cliente, renda, situação, saldo cashback, histórico e contadores por aba. Capturar foto, alterar, cadastrar receita, iniciar venda, abrir O.S., apagar e anonimizar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-14",
        "titulo": "Ficha → Vendas",
        "linha": 27,
        "ancora": "s-14",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico e total da venda associada. A ficha abriu com texto de nenhuma compra no estado vazio e com contador após a venda."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-15",
        "titulo": "Ficha → Trocas",
        "linha": 28,
        "ancora": "s-15",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico de trocas do cliente e estado vazio."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-16",
        "titulo": "Ficha → O.S.",
        "linha": 29,
        "ancora": "s-16",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Contagem, valor total, número da O.S., valor e estados de entrega e venda."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-17",
        "titulo": "Ficha → Receitas",
        "linha": 30,
        "ancora": "s-17",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Quantidade, receita, situação de validade e data de validade."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-18",
        "titulo": "Ficha → Crediário",
        "linha": 31,
        "ancora": "s-18",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Total de crediário, parcelas abertas, montante aberto, montante vencido e título. Abriu com saldo R$ 90 após a baixa parcial."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-19",
        "titulo": "Ficha → Renegociações",
        "linha": 32,
        "ancora": "s-19",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico de renegociações e estado vazio."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-20",
        "titulo": "Ficha → Cheques",
        "linha": 33,
        "ancora": "s-20",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico de cheques do cliente e estado vazio."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-21",
        "titulo": "Ficha → Marketing",
        "linha": 34,
        "ancora": "s-21",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Histórico de comunicações e estado vazio."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-22",
        "titulo": "Ficha → Arquivos anexados",
        "linha": 35,
        "ancora": "s-22",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Área de anexos e QR Code de integração móvel."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-23",
        "titulo": "Ficha → Alterar",
        "linha": 36,
        "ancora": "s-23",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "clientes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Reabre a identificação pessoal ou jurídica, endereço, contatos, dados comerciais, limite e observação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-24",
        "titulo": "Ficha → Cadastrar Receita",
        "linha": 37,
        "ancora": "s-24",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receitas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Médico/optometrista, receita válida até, esférico, cilíndrico, eixo, DNP, altura em longe OD, longe OE, perto OD e perto OE. Adição, imagem da receita, QR Code, voltar e salvar. A grade tem 20 células de medida mais a adição."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-25",
        "titulo": "Produtos → lista e filtros",
        "linha": 43,
        "ancora": "s-25",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca por descrição, referência, código de barras, grupo, grife ou fornecedor, situação de arquivamento, grupo, subgrupo, grife, fornecedor, período e ordenação por referência ou descrição. Novo Produto, Baixar Planilhas Modelos, Importar Planilhas, Histórico de Importações e três exportações, completa, preço e estoque, e dados do produto."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-26",
        "titulo": "Novo Produto → referência",
        "linha": 44,
        "ancora": "s-26",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Referência, Continuar e Cancelar. Referência vazia gera numeração automática. Uma referência existente abre o cadastro para edição."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-27",
        "titulo": "Produto → dados principais",
        "linha": 45,
        "ancora": "s-27",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nome, referência, GTIN/EAN-13, unidade, grupo, subgrupo, grife, fornecedores, venda somente com O.S. e controlar estoque. Unidade lista FR, KIT, PAR, PC e UN. Grife exigida na gravação testada."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-28",
        "titulo": "Produto → características adicionais",
        "linha": 46,
        "ancora": "s-28",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cor, tamanho, formato, gênero, tipo de lente. Gênero feminino, masculino ou unissex. Tipo monofocal, bifocal, multifocal, ocupacional ou lente de contato."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-29",
        "titulo": "Produto → lente oftálmica multifocal",
        "linha": 47,
        "ancora": "s-29",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lentes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Índice de refração 1.50, 1.53, 1.56, 1.59, 1.60, 1.67 e 1.74. Grade com esférico mínimo/máximo, cilíndrico mínimo/máximo, soma máxima Esf + Cil, adição mínima/máxima e prisma mínimo/máximo. Indicações O.S. nos critérios vinculados."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-30",
        "titulo": "Produto → lente monofocal e lente de contato",
        "linha": 48,
        "ancora": "s-30",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lentes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Monofocal apresentou diâmetro de lente com opções positiva e negativa e retirou adição da parte observada da grade. Contato apresentou curva base BC e diâmetro DIA, além dos campos de grau."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-31",
        "titulo": "Produto → preço e estoque por empresa",
        "linha": 49,
        "ancora": "s-31",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ativação por empresa, validade, localização, custo, percentual de lucro, lucro em reais, venda, quantidade atual e mínima. A edição exibe o preço e o estoque de cada loja."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-32",
        "titulo": "Produto → imagens, observação e vitrine",
        "linha": 50,
        "ancora": "s-32",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cinco posições de imagem, visualização, recorte, impressão e exclusão de imagem, QR Code, observação, editor de descrição, lente, ponte, haste, material, modelo e publicação por empresa. Materiais incluem acetato, metal, titânio, alumínio, aço inox, madeira, injetados, silicone e nylon."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-33",
        "titulo": "Produto → informações fiscais expandidas",
        "linha": 51,
        "ancora": "s-33",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-fiscais",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "NCM, CEST e operações dentro e fora do estado com CFOP de venda, devolução de compra, remessa em garantia e transferência. Configuração vinculada ao produto ou grupo, com emissão de NF-e/NFC-e em módulo próprio."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-34",
        "titulo": "Produtos → histórico de importação/exportação",
        "linha": 52,
        "ancora": "s-34",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "historico-arquivos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, planilha, usuário, situação, tipo da data, período, busca, abas de importações e exportações. Disponibilidade de download por 12 meses informada na tela."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-35",
        "titulo": "Promoções → lista",
        "linha": 53,
        "ancora": "s-35",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "promocoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, status, tipo de período, período, Nova Promoção e Buscar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-36",
        "titulo": "Nova Promoção",
        "linha": 54,
        "ancora": "s-36",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "promocoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nome, empresa, data de início e fim, descrição, vincular todos os clientes, importar clientes, tipo de promoção, aplicar o mesmo desconto, busca de produto e leitor. Tipos percentual de desconto, valor de desconto e preço final."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-37",
        "titulo": "Promoções → Filtrar Produtos",
        "linha": 55,
        "ancora": "s-37",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "promocoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Grupo, subgrupo, grife ou fornecedor, incluir todos, voltar e cancelar. Depende das tabelas de produto."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-38",
        "titulo": "Orçamentos → lista",
        "linha": 61,
        "ancora": "s-38",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "orcamentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Filtros de pesquisa, funcionário, Buscar e Novo Orçamento."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-39",
        "titulo": "Novo Orçamento → dados principais",
        "linha": 62,
        "ancora": "s-39",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "orcamentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, funcionário, data do registro, data de validade, vincular cadastro de cliente Sim/Não e observação. Quando vinculado, busca por nome, apelido, CPF ou RG, DDI e telefone."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-40",
        "titulo": "Orçamento → produtos e serviços",
        "linha": 63,
        "ancora": "s-40",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "orcamentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Leitor de código de barras, busca por nome/referência/código, quantidade e preço. A grade exibe tipo, referência, unidade, produto, validade, quantidade, valor unitário, ajuste, valor líquido, acréscimo/desconto e total. Desconto e acréscimo em percentual e em reais. Incluir, cancelar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-41",
        "titulo": "Orçamento → validação",
        "linha": 64,
        "ancora": "s-41",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "orcamentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Exigiu telefone de contato para gravar mesmo com cliente vinculado. O item, o preço e o valor total foram conferidos. A conversão ficou pendente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-42",
        "titulo": "O.S. → lista",
        "linha": 70,
        "ancora": "s-42",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, tipo, período de registro ou outro evento, situação de entrega, adiantamento total/parcial/sem adiantamento, filtros avançados, filtro simples, limpar e buscar. Resumo por laboratório e médico/optometrista. Com registro aparecem relatório, exportação, gerar venda, entregar ou imprimir em lote."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-43",
        "titulo": "Nova O.S. → dados principais",
        "linha": 71,
        "ancora": "s-43",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, tipo de O.S., data/hora do registro, funcionário, número bloqueado, busca de cliente, data/hora prometida de entrega, origem e observação. A escolha do cliente abre resumo e receitas existentes."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-44",
        "titulo": "O.S. → receita nova ou existente",
        "linha": 72,
        "ancora": "s-44",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Abas das receitas recentes e Nova Receita. Médico/optometrista, validade, esférico, cilíndrico, eixo, DNP, altura nas quatro posições longe/perto e OD/OE, adição. Nova receita, modal de regras, limpar dados, QR Code, anexar imagem/PDF, apenas anexar e enviar para preencher por IA."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-45",
        "titulo": "O.S. → produtos e serviços",
        "linha": 73,
        "ancora": "s-45",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Pesquisa por nome, referência ou código, leitor de código, cadastrar novo produto, quantidade, unitário e incluir item. Tipo, referência, unidade, produto ou serviço, quantidade, preço unitário, ajuste, unitário líquido, acréscimo/desconto e total na grade. Apagar item."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-46",
        "titulo": "O.S. → adiantamento",
        "linha": 74,
        "ancora": "s-46",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Forma de pagamento, valor, data do lançamento no caixa, quantidade de parcelas, código de autorização, caixa/gaveta e Registrar. Parcelas e autorização aparecem bloqueadas no estado inicial."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-47",
        "titulo": "O.S. → laboratório e lente",
        "linha": 75,
        "ancora": "s-47",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Laboratório, montagem em loja ou laboratório, possui receita, lente pronta ou surfaçada, materiais policarbonato/resina/Trivex, descrição, coloração, tratamentos, CRO, CVP, distância de leitura, olho dominante, corredor e seleção de desenho de 1 a 8."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-48",
        "titulo": "O.S. → armação e medidas especiais",
        "linha": 76,
        "ancora": "s-48",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tipo friso/fio de nylon, furo/parafuso, metal ou zilo/acetato. Aro, ponte, aro + ponte, maior diagonal, altura vertical, distância pupilar, longe OD/OE, perto OD/OE, cinco posições de gravação indelével, distância vértice, inclinação pantoscópica, Framefit, distância entre hastes, distância frontal, ângulo panorâmico, nascimento, área privilegiada e distância de visão."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-49",
        "titulo": "O.S. → anexos e impressão",
        "linha": 77,
        "ancora": "s-49",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Anexar documento, salvar, imprimir e voltar. Prévia oferece as vias aplicáveis à O.S., à loja, ao cliente e ao laboratório segundo a configuração."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-50",
        "titulo": "O.S. → ações e editar",
        "linha": 78,
        "ancora": "s-50",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Editar, Vender, Imprimir, Ocorrência e Opções. A edição reabre os dados de registro, cliente, receita, produtos, adiantamento, lentes, armação e documentos e mostra histórico de etapas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-51",
        "titulo": "O.S. → ocorrência",
        "linha": 79,
        "ancora": "s-51",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "ordens-servico",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Diálogo “Incluir ocorrência?” com identificação da O.S., mensagem, confirmação e cancelamento. Após gravar, a mensagem reapareceu na edição."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-52",
        "titulo": "Vendas → lista",
        "linha": 85,
        "ancora": "s-52",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "vendas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, No. Venda, período, funcionário, situação e busca simples/avançada. Resumo de número, tíquete médio, total bruto, desconto, acréscimo, crédito de trocas e total líquido. Imprimir, exportar, SMS, comprovante e gerar/ver pós-venda."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-53",
        "titulo": "Venda → dados principais e importação",
        "linha": 86,
        "ancora": "s-53",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pdv",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, funcionário, data, Importar Ordem de Serviço e observação. O atalho Vender na linha da O.S. trouxe a ordem, o cliente e os itens."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-54",
        "titulo": "Venda → itens e totalização",
        "linha": 87,
        "ancora": "s-54",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pdv",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Leitor, busca, cadastro rápido, quantidade, preço, grade de origem, tipo, referência, unidade, descrição, validade, quantidade, unitário, ajuste, líquido, acréscimo/desconto, total por linha, desconto e acréscimo financeiramente em percentual e reais, valor líquido e gerar cashback."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-55",
        "titulo": "Venda → finalização e recebimento",
        "linha": 88,
        "ancora": "s-55",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pdv",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cliente, origem, forma de pagamento, valor, parcelas, primeiro vencimento, código de autorização, Receber, apagar pagamento lançado, valor recebido, restante, termo de garantia, salvar e voltar. Termo de garantia remete à configuração da empresa."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-56",
        "titulo": "Venda → pós-gravação",
        "linha": 89,
        "ancora": "s-56",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "vendas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Impressão de Documentos da Venda, Imprimir/Salvar e Fechar. Na linha da venda, Cancelar, Apagar, Iniciar troca e Duplicar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-57",
        "titulo": "Venda Mais → Atendimentos",
        "linha": 90,
        "ancora": "s-57",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fila-balcao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tela inicial explica fila e contagem de atendimentos ganhos/perdidos, motivos de perda e PIN individual do vendedor. Ir para cadastros. Operação da fila depende de PIN."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-58",
        "titulo": "Venda Mais → Metas",
        "linha": 91,
        "ancora": "s-58",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "metas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Visão introdutória de metas da loja e do funcionário, previsão e gráfico de evolução. Ação Definir metas. O formulário de configuração ficou pendente de confirmação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-59",
        "titulo": "Venda Mais → Pós-Venda",
        "linha": 92,
        "ancora": "s-59",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pos-venda",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca por cliente, número da venda ou O.S. Quadro com primeira, segunda e terceira etapas, tarefas do dia e futuras, configurações de etapa e exportação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-60",
        "titulo": "Pós-Venda → filtros e configuração",
        "linha": 93,
        "ancora": "s-60",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pos-venda",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Funcionários, status no prazo/último dia/atrasados/apagadas/concluídos, data da venda e marcador. Criação automática/manual, referência na data de venda/entrega e responsável por tarefa. Importação de vendas com início, fim e seleção."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-61",
        "titulo": "Campanhas → lista",
        "linha": 99,
        "ancora": "s-61",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "campanhas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, filtro e busca, abas Agendadas, Enviando, Enviadas, Rascunhos e Canceladas. Rascunho oferece duplicar, excluir, editar filtros e configurações."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-62",
        "titulo": "Campanha → público e previsão",
        "linha": 100,
        "ancora": "s-62",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "campanhas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, nome obrigatório, clientes ativos dessa empresa ou de toda a rede, contador de clientes e telefones, criar/remover filtro e atualizar previsão."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-63",
        "titulo": "Campanha → filtros",
        "linha": 101,
        "ancora": "s-63",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "campanhas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tipo Pós-venda, Financeiro ou Relacionamento. Em Relacionamento foram vistos aniversário entre datas, idade entre, cidade, bairro, renda entre valores e sexo. Critério obrigatório quando existe filtro."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-64",
        "titulo": "Campanha → mensagem e agendamento",
        "linha": 102,
        "ancora": "s-64",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "campanhas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agora ou Agendar, data, hora de 8h a 21h, escolher ou criar mensagem, voltar e salvar. A previsão com zero destinatários permitiu criar rascunho. A tela condiciona envio ou agendamento à escolha da mensagem."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-65",
        "titulo": "Histórico de envio de SMS",
        "linha": 103,
        "ancora": "s-65",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "historico-sms",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, filtros e categorias Aniversário, Avulsa, Cobrança, Marketing, Ordem de Serviço, Receita Vencida e Venda."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-66",
        "titulo": "Modelos de SMS → lista e novo",
        "linha": 104,
        "ancora": "s-66",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "modelos-sms",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Categorias Aniversário, Cobrança, Ordem de Serviço, Venda e Receita Vencida. Novo modelo com tipo, identificação, corpo de até 120 caracteres e inclusão por empresa."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-67",
        "titulo": "Eventos de SMS → lista e novo",
        "linha": 105,
        "ancora": "s-67",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "eventos-sms",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, aplicar filtro e novo evento. Nome, status, todos os dias, hora de envio e mensagem do catálogo. Requer modelo e canal habilitado para automação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-68",
        "titulo": "Estoque → Acerto",
        "linha": 111,
        "ancora": "s-68",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa e busca de produto. A tela parte da seleção da empresa e do item a ajustar. Detalhe de gravação ficou pendente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-69",
        "titulo": "Estoque → Posição Atual",
        "linha": 112,
        "ancora": "s-69",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "estoque",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, grupos, subgrupos, grifes, fornecedores e período. Colunas de referência, unidade, produto, grife, grupo, subgrupo, fornecedores, em O.S., estoque atual e mínimo, custo, vendas e compras no período."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-70",
        "titulo": "Entrada de Produtos → lista e importação",
        "linha": 113,
        "ancora": "s-70",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, status Pedido/Compra/Concluída, tipo de período (lançamento, estoque ou pagamento), período. Novo Pedido, importação XML, configurar, imprimir, baixar XML e enviar ao contador."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-71",
        "titulo": "Entrada → dados do pedido e fornecedor",
        "linha": 114,
        "ancora": "s-71",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, data, número do documento e observação. Busca do fornecedor por nome, referência ou cidade, novo fornecedor, razão social, CNPJ e endereço."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-72",
        "titulo": "Entrada → dados da compra",
        "linha": 115,
        "ancora": "s-72",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Número de itens, quantidade total e valor total. Manter preço ou percentual de lucro; calcular por custo médio ou última compra; considerar estoque negativo como zero ou como saldo. O sistema valida a correspondência dos totais com as linhas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-73",
        "titulo": "Entrada → produto e conversão de unidade",
        "linha": 116,
        "ancora": "s-73",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Leitor, busca por nome/referência/código, quantidade da compra, custo total e embalagem. Após inclusão aparecem quantidade, custo unitário, quantidade e custo de venda, validade, estoque, custo, margem e venda em valores atuais e novos."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-74",
        "titulo": "Entrada → pagamento vinculado",
        "linha": 117,
        "ancora": "s-74",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Informar dados de pagamento, plano de conta, tipo de documento, descrição do contas a pagar, parcela única ou várias, valor, emissão, mês de competência, vencimento, cobrança paga e anexar arquivo."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-75",
        "titulo": "Entrada → efetivação e reversão",
        "linha": 118,
        "ancora": "s-75",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "compras",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Editar e imprimir. Lançar estoque e Lançar Contas a Pagar abrem confirmações independentes. Após lançar, aparecem Desfazer lançamento, Gerar Etiquetas e Remover Contas A Pagar. A linha oferece Apagar antes dos lançamentos."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-76",
        "titulo": "Estoque → Etiquetas por produto",
        "linha": 119,
        "ancora": "s-76",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "etiquetas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, modelo, pesquisa por produto, ajuda e manual, dados de impressão e etiquetas utilizadas. Incluir item, total de itens e etiquetas, finalizar e gerar. A tela informa limite de 500 por geração."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-77",
        "titulo": "Etiquetas → pesquisa por categorias e datas",
        "linha": 120,
        "ancora": "s-77",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "etiquetas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Pesquisa por categorias, data de cadastro ou data de importação. Escolha do modelo, parâmetros de impressão e seleção de produtos. Uma compra lançada oferece Gerar Etiquetas diretamente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-78",
        "titulo": "Inventário → lista",
        "linha": 121,
        "ancora": "s-78",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, filtro e período. Novo Inventário."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-79",
        "titulo": "Inventário → seleção de produtos",
        "linha": 122,
        "ancora": "s-79",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, validade vencida/a vencer, período, busca, grupos, subgrupos, grifes, fornecedores, somente produtos com estoque positivo e identificação do inventário. Colunas referência, unidade, produto, grupo, subgrupo, grife, fornecedores e estoque."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-80",
        "titulo": "Inventário → contagem",
        "linha": 123,
        "ancora": "s-80",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Descrição, contagem individual ou em lista, impressão da lista, leitor de código, busca de produto, quantidade, validade, incluir item e conferir. Grade com referência, produto, validade, contagem, estoque atual e diferença."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-81",
        "titulo": "Inventário → conferência",
        "linha": 124,
        "ancora": "s-81",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Contadores de estoque negativo, igualdade, estoque maior e menor. Filtros por contado e não contado, e por diferença. Continuar contagem ou concluir e atualizar estoque."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-82",
        "titulo": "Inventário → concluído",
        "linha": 125,
        "ancora": "s-82",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "inventarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Identificação, valor do estoque, total de produtos e unidades. Grade de referência/produto, em O.S., estoque total, validade, custo unitário e total."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-83",
        "titulo": "Estoque → Histórico Movimentação",
        "linha": 126,
        "ancora": "s-83",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "movimentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, área de filtro e busca de movimentações."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-84",
        "titulo": "Estoque → Zerar Estoque",
        "linha": 127,
        "ancora": "s-84",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "estoque",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, opções de filtro e Atualizar. Comando observado em leitura."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-85",
        "titulo": "Contas a Pagar → lista/importação",
        "linha": 133,
        "ancora": "s-85",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pagar",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, fornecedor, plano de conta, situação, tipo de período, período, tipo de documento, busca e limpar. Importa Excel, LibreOffice Calc, CSV e XML. Novo, relatório completo, exportar, ordenar, alterar, baixar, cancelar e apagar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-86",
        "titulo": "Contas a Pagar → parcela única",
        "linha": 134,
        "ancora": "s-86",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pagar",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, fornecedor, plano de conta, tipo de documento, descrição, número, valor, emissão, mês de competência, vencimento, cobrança paga e arquivo."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-87",
        "titulo": "Contas a Pagar → várias parcelas",
        "linha": 135,
        "ancora": "s-87",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pagar",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dados do título, quantidade, valor total, vencimento inicial e intervalo de repetição, com grade de parcelas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-88",
        "titulo": "Contas a Pagar → conta recorrente",
        "linha": 136,
        "ancora": "s-88",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "pagar",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dados do título e modalidade de repetição recorrente. A associação exata entre os campos condicionais e suas opções ficou pendente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-89",
        "titulo": "Contas a Receber → lista",
        "linha": 137,
        "ancora": "s-89",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, nosso número, código de barras, modalidade da busca, termo, situação, tipo do período, datas e tipo de cobrança/documento. Busca por nome/apelido, CPF, RG, CNPJ, inscrição estadual, venda, documento ou código externo. Situações em aberto, pago, em atraso, cancelado ou renegociado. Novo, relatório, cobrança, alterar, baixar, renegociar e cancelar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-90",
        "titulo": "Contas a Receber → parcela única",
        "linha": 138,
        "ancora": "s-90",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, cliente, plano de conta, tipo de documento, tipo de cobrança, número, descrição, valor, vencimento e Recebido."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-91",
        "titulo": "Contas a Receber → várias parcelas",
        "linha": 139,
        "ancora": "s-91",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Quantidade, valor total, vencimento da primeira parcela, intervalo mensal fixo ou repetição, frequência em dias/semanas/meses/anos, grade parcela, vencimento e valor."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-92",
        "titulo": "Contas a Receber → baixa",
        "linha": 140,
        "ancora": "s-92",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, venda, parcela, vencimento, valor, multa/juros, valor a receber, desconto, acréscimo, empresa da baixa, data de recebimento e forma de pagamento. Valor, parcelas, código de autorização, Receber, apagar meio e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-93",
        "titulo": "Contas a Receber → saldo da baixa parcial",
        "linha": 141,
        "ancora": "s-93",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Total dos meios, diferença, saldo restante e ações Incluir nova parcela, Adicionar diferença na próxima parcela ou Distribuir diferença entre as parcelas. Grade com parcela, vencimento, valor e recebimento."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-94",
        "titulo": "Contas a Receber → comprovante",
        "linha": 142,
        "ancora": "s-94",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Prévia do comprovante após gravar a baixa. Fechar, salvar documento e imprimir."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-95",
        "titulo": "Caixa → posição atual",
        "linha": 143,
        "ancora": "s-95",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "sessoes-caixa",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, data, seleção do caixa, status, data e hora da abertura, movimentos, entradas, saídas e resumo por forma de pagamento. Imprimir, ajuste de saldo inicial, sangria, suprimento e fechar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-96",
        "titulo": "Caixa → ajuste de saldo",
        "linha": 144,
        "ancora": "s-96",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "sessoes-caixa",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Saldo inicial, cancelar e confirmar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-97",
        "titulo": "Caixa → sangria",
        "linha": 145,
        "ancora": "s-97",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "sessoes-caixa",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Pagamento de despesa ou transferência para outra conta. Categoria, fornecedor, histórico, mês de competência, valor pago e comprovante. Cancelar e confirmar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-98",
        "titulo": "Caixa → suprimento",
        "linha": 146,
        "ancora": "s-98",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "sessoes-caixa",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Transferência ou nova entrada. Conta de origem, histórico e valor. Transferência contempla contas da empresa ou de outra empresa da rede."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-99",
        "titulo": "Caixa → fechamento",
        "linha": 147,
        "ancora": "s-99",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "sessoes-caixa",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Confirmação de fechamento para o caixa selecionado, com cancelar e confirmar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-100",
        "titulo": "Fluxo Financeiro",
        "linha": 148,
        "ancora": "s-100",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fluxo-financeiro",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresas, tipo de período semana/mês/ano, mês, períodos com previsto, realizado e totais, categorias, receitas de vendas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-101",
        "titulo": "Resultado",
        "linha": 149,
        "ancora": "s-101",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "resultado",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, tipo de período semana/mês/ano, mês, lançamentos do período, exportar, imprimir resumido e detalhado."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-102",
        "titulo": "Recebimentos Cartão",
        "linha": 150,
        "ancora": "s-102",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "cartoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, situação antecipado/não antecipado, tipo de recebimento (vendas, O.S. ou baixa), tipo de data, datas do período e formas de pagamento crédito/débito."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-103",
        "titulo": "Antecipações",
        "linha": 151,
        "ancora": "s-103",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "antecipacoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, período e busca. Períodos incluem hoje, ontem, esta semana, este mês, próximos períodos e até o fim do mês/ano."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-104",
        "titulo": "Cobrança Bancária → Remessas",
        "linha": 152,
        "ancora": "s-104",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "remessas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, cobrança bancária e lista de arquivos gerados."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-105",
        "titulo": "Cobrança Bancária → Retornos",
        "linha": 153,
        "ancora": "s-105",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "retornos-bancarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, cobrança bancária e importação de arquivo após selecionar a cobrança."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-106",
        "titulo": "Pedidos Faturados → Zeiss",
        "linha": 154,
        "ancora": "s-106",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "zeiss",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Na empresa sem integração operacional, abriu a configuração Zeiss. Empresa, fornecedor, ativar integração e parâmetros para lançar boleto no contas a pagar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-107",
        "titulo": "Pagamento Pedidos → Zeiss",
        "linha": 155,
        "ancora": "s-107",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "zeiss",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, paciente, número, situação, período, limpar e buscar. Status aguardando fechamento, aguardando pagamento e pago."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-108",
        "titulo": "Cheques",
        "linha": 156,
        "ancora": "s-108",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "cheques",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, tipo do período emissão ou depósito, período e busca."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-109",
        "titulo": "Renegociações",
        "linha": 157,
        "ancora": "s-109",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "renegociacoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, status ativo/cancelado, período e busca."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-110",
        "titulo": "Trocas",
        "linha": 158,
        "ancora": "s-110",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "trocas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, situação do crédito, tipo do período e busca. Situações utilizado, não utilizado, inutilizado ou apagado. Data de troca ou utilização."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-111",
        "titulo": "Contas",
        "linha": 159,
        "ancora": "s-111",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "contas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, nova conta, lista e ações, consulta lateral, editar e excluir."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-112",
        "titulo": "Documentos Fiscais → lista",
        "linha": 160,
        "ancora": "s-112",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, tipo de documento NF-e/NFC-e/CF-e SAT, tipo de nota, número fiscal, venda ou O.S., data e busca. Tipos venda, devolução, remessa em garantia, importação e outros."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-113",
        "titulo": "Documentos Fiscais → estados",
        "linha": 161,
        "ancora": "s-113",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Emitidos, Rascunhos, Contingência Offline/Rejeitadas, Falha de Comunicação, Em Processamento, Cancelados, Denegados e Resultado Busca. Alguns estados exibem filtros adicionais de período."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-114",
        "titulo": "Documentos Fiscais → Nova Nota",
        "linha": 162,
        "ancora": "s-114",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Menu de devolução manual ou por XML, remessa em garantia manual ou por XML, venda, importação e outros tipos."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-115",
        "titulo": "Documentos Fiscais → inutilização",
        "linha": 163,
        "ancora": "s-115",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Escolher nota fiscal do consumidor (NFC-e) ou nota fiscal (NF-e), voltar e Inutilizar Notas. A etapa de envio não foi exercitada."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-116",
        "titulo": "Produtos Vendidos",
        "linha": 171,
        "ancora": "s-116",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos-vendidos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, abrangência dos produtos, parâmetros de período, grupos, consulta, ordenação e buscar. Períodos rápidos, como ontem, 7 ou 30 dias, meses atual/anterior e outro período. A tela informa que itens devolvidos em troca ficam fora do relatório."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-117",
        "titulo": "Produtos Sem Giro",
        "linha": 172,
        "ancora": "s-117",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "produtos-sem-giro",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, quantidade de dias sem giro, grupos, filtros de produto, busca e ordenação por descrição."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-118",
        "titulo": "Receitas Vencidas",
        "linha": 173,
        "ancora": "s-118",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "receitas-vencidas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, ocultar clientes com novas receitas, buscar e período rápido, de mês anterior a próximo mês, ou intervalo escolhido."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-119",
        "titulo": "Aniversários",
        "linha": 174,
        "ancora": "s-119",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "aniversarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa e período rápido ou data escolhida."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-120",
        "titulo": "Vendas",
        "linha": 175,
        "ancora": "s-120",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-vendas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, funcionários, formas de pagamento, agrupamento, período e busca."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-121",
        "titulo": "Extrato Financeiro",
        "linha": 176,
        "ancora": "s-121",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "extrato-financeiro",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, contas, período rápido ou intervalo e busca."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-122",
        "titulo": "Posição Atual do Estoque",
        "linha": 177,
        "ancora": "s-122",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-estoque",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, grupos, demais filtros do catálogo, Buscar, Imprimir Relatório e Exportar Relatório."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-123",
        "titulo": "Caixas",
        "linha": 178,
        "ancora": "s-123",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-caixas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, modelo, período e caixa. Resumo diário, diário detalhado, consolidado por data e consolidado por forma de pagamento. Buscar e imprimir."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-124",
        "titulo": "Contas a Pagar",
        "linha": 179,
        "ancora": "s-124",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-pagar",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, situação, tipo de período, documento, intervalo, ordenação, limpar e buscar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-125",
        "titulo": "Contas a Receber",
        "linha": 180,
        "ancora": "s-125",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-receber",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, status, tipo de período, tipo de cobrança, intervalo, ordenação, limpar e buscar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-126",
        "titulo": "Livro de Receitas",
        "linha": 181,
        "ancora": "s-126",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "livro-receitas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, evento usado para datas (registro, previsão, venda, entrega, perda ou cancelamento), período e imprimir."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-127",
        "titulo": "Comissões",
        "linha": 182,
        "ancora": "s-127",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-comissao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Na empresa testada, redirecionou a Parâmetro de Comissão. Consultar [Gestão de comissões](#gestão-de-comissões-e-cadastros)."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-128",
        "titulo": "Comissões por Gerente/Equipe",
        "linha": 183,
        "ancora": "s-128",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "relatorio-comissoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, gerente/equipe, período e busca."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-129",
        "titulo": "Validade de produtos",
        "linha": 184,
        "ancora": "s-129",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "validade-produtos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, grupos, critério de validade, período, busca de vencidos ou dos próximos 30, 60 ou 90 dias."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-130",
        "titulo": "Configuração Gerente/Equipe",
        "linha": 190,
        "ancora": "s-130",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "equipes-comissao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa e quadro de equipes. Destino para vincular gerente aos funcionários antes do cálculo. Cadastro e apuração ficaram em leitura."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-131",
        "titulo": "Parâmetro de Comissão",
        "linha": 191,
        "ancora": "s-131",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-comissao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, configuração por funcionário, forma de pagamento ou funcionário e grupo, data-base do cálculo e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-132",
        "titulo": "Parâmetro por Gerente/Equipe",
        "linha": 192,
        "ancora": "s-132",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-comissao",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, gerente/equipe, critério de data da venda e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-133",
        "titulo": "Convênios → lista e novo",
        "linha": 193,
        "ancora": "s-133",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "convenios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, novo, formulário de convênio, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-134",
        "titulo": "Contas → nova conta",
        "linha": 194,
        "ancora": "s-134",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "contas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dados principais e informações bancárias. Nova Conta, ações por conta, voltar e salvar. A empresa contextualiza a conta."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-135",
        "titulo": "Formas Pagamento → lista e nova",
        "linha": 195,
        "ancora": "s-135",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "formas-pagamento",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, nova, simular pagamento, configuração ao finalizar venda e configuração da NFC-e. Formas iniciais incluíam carnê, cartões de crédito/débito, cheque e dinheiro."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-136",
        "titulo": "Grifes → lista e nova",
        "linha": 196,
        "ancora": "s-136",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "grifes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, nome da grife, contador de vínculo em lista, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-137",
        "titulo": "Médico / Optometrista → lista e novo",
        "linha": 197,
        "ancora": "s-137",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "medicos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca de profissional, dados principais, bloco de endereço, voltar e salvar. Relaciona-se à receita, à O.S. e aos relatórios."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-138",
        "titulo": "Responsáveis Técnicos → lista e novo",
        "linha": 198,
        "ancora": "s-138",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "responsaveis-tecnicos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, busca, inclusão de responsável técnico, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-139",
        "titulo": "Grupos de Produtos → lista e novo",
        "linha": 199,
        "ancora": "s-139",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "grupos-produto",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, cadastro por grupo, aba Produto e Config. Fiscais. NCM primeiro, CEST por código ou descrição, nova configuração fiscal, CFOP de entrada/saída, ICMS e ICMS substituição tributária dentro e fora do estado."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-140",
        "titulo": "Subgrupos de Produtos → lista e novo",
        "linha": 200,
        "ancora": "s-140",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "subgrupos-produto",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, cadastro de nome do subgrupo, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-141",
        "titulo": "Plano de Contas → lista e nova conta",
        "linha": 201,
        "ancora": "s-141",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "plano-contas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca, hierarquia de categorias e conta pai, com opção sem conta pai. Voltar e salvar. Categorias alimentam venda, compra, baixas, caixa e resultado."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-142",
        "titulo": "Configuração DRE",
        "linha": 202,
        "ancora": "s-142",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "resultado",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Formulário incorporado do Painel Estratégico. Perguntas iniciais de nome e e-mail, anterior, próxima e OK. O acesso ao demonstrativo ficou condicionado a essa etapa."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-143",
        "titulo": "Configurações Fiscais (Produto) → lista e nova",
        "linha": 203,
        "ancora": "s-143",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-fiscais",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "CFOP entrada e saída, ICMS e ICMS substituição tributária. Dentro e fora do estado, filtrar produtos, sair e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-144",
        "titulo": "Alíquota Automática → lista e nova",
        "linha": 204,
        "ancora": "s-144",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "regras-fiscais",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estado de destino e opções da alíquota, incluindo base única. A tela de compras menciona base única/dupla para DIFAL."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-145",
        "titulo": "Tipos de Documento (Financeiro) → lista e novo",
        "linha": 205,
        "ancora": "s-145",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "tipos-documento",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Tipo de documento. Exemplos de catálogo cheque, duplicata, nota fiscal, nota promissória, pedido e recibo."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-146",
        "titulo": "Tipos de Tratamento → lista e novo",
        "linha": 206,
        "ancora": "s-146",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "tratamentos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nome do tratamento. Lista inicial Easy Clean, No-Risk, Optkot e Outros. Alimenta seleção de tratamentos da O.S."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-147",
        "titulo": "Tipos de Material → lista e novo",
        "linha": 207,
        "ancora": "s-147",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "materiais",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nome do material de lente. Lista inicial policarbonato, resina e Trivex."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-148",
        "titulo": "Unidades → lista e nova",
        "linha": 208,
        "ancora": "s-148",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "unidades-produto",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Sigla e descrição de unidade. Voltar e salvar. Unidades de compra e venda relacionam-se à conversão da entrada."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-149",
        "titulo": "Cores → lista e nova",
        "linha": 209,
        "ancora": "s-149",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "cores",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastro de cor, voltar e salvar. Usado em atributos do produto."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-150",
        "titulo": "Tamanhos → lista e novo",
        "linha": 210,
        "ancora": "s-150",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "tamanhos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastro de tamanho, voltar e salvar. Usado em atributos do produto."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-151",
        "titulo": "Formatos → lista e novo",
        "linha": 211,
        "ancora": "s-151",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "formatos",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastro de formato, voltar e salvar. Usado em atributos do produto."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-152",
        "titulo": "Origens Cliente → lista e nova",
        "linha": 212,
        "ancora": "s-152",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "origens-cliente",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Filtro ativo, cadastro de origem, voltar e salvar. Aparece nas telas de cliente, venda e O.S."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-153",
        "titulo": "Tipos/Etapas O.S. → lista",
        "linha": 213,
        "ancora": "s-153",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "tipos-os",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Seleção de tipo, novo tipo, nova etapa/fase e cadastrar agora."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-154",
        "titulo": "Tipos/Etapas O.S. → novo tipo",
        "linha": 214,
        "ancora": "s-154",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "tipos-os",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dados do tipo e empresa, comportamento da ordem e configuração de impressão. Quantidade de vias após salvar, conteúdo da via da ótica, do cliente e do laboratório."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-155",
        "titulo": "Tipos/Etapas O.S. → nova etapa/fase",
        "linha": 215,
        "ancora": "s-155",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "etapas-os",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Etapa de um tipo de O.S. selecionado, campos de configuração da etapa, voltar e salvar. As opções condicionais de transição ficaram pendentes."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-156",
        "titulo": "Situações Contas a Receber → lista e nova",
        "linha": 216,
        "ancora": "s-156",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "situacoes-cobranca",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nova situação, cadastrar agora, formulário da situação e gravar. O painel aponta para este cadastro antes de organizar baixas por situação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-157",
        "titulo": "Modelo de permissões → lista e novo",
        "linha": 217,
        "ancora": "s-157",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "modelos-permissoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastrar usuário, novo, identificação e painéis de permissões por módulo. Voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-158",
        "titulo": "Grupo de permissões → lista e novo",
        "linha": 218,
        "ancora": "s-158",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "grupos-permissoes",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Cadastrar usuário, novo, identificação e painéis de permissões por módulo. Áreas de painel, clientes, produtos/lentes, metas, atendimentos, vendas, pós-venda, trocas, O.S., pedidos integrados, fiscal/SPED, contas, caixa, comissões, integração, estoque, promoção, orçamento, marketing, relatórios e cadastros."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-159",
        "titulo": "Minhas Empresas → lista e nova",
        "linha": 219,
        "ancora": "s-159",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lista da empresa e status da avaliação. Nova Empresa abre dados principais, endereço, outras informações e regime tributário."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-160",
        "titulo": "Fornecedores → lista e novo",
        "linha": 220,
        "ancora": "s-160",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "fornecedores",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Busca e exportar. Novo fornecedor com dados principais, endereço, contatos, representantes, mais informações, novo contato, novo representante, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-161",
        "titulo": "Funcionários → lista e novo",
        "linha": 221,
        "ancora": "s-161",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "equipe",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa e situação ativo/inativo, novo funcionário, dados principais, função, endereço, observação, QR Code, voltar e salvar. Vendedor alimenta venda, metas, pós-venda, comissões e PIN na fila."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-162",
        "titulo": "Usuários → lista e novo",
        "linha": 222,
        "ancora": "s-162",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "usuarios",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Status, novo, usuário, e-mail e limites na lista. Formulário de dados principais e permissões de acesso, perfil, QR Code, voltar e salvar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-163",
        "titulo": "Assinaturas",
        "linha": 223,
        "ancora": "s-163",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "assinaturas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lista em estado vazio na conta de avaliação."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-164",
        "titulo": "Integrações → Zeiss",
        "linha": 224,
        "ancora": "s-164",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "zeiss",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Empresa, fornecedor, ativar integração, parâmetros do boleto no contas a pagar e plano de contas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-165",
        "titulo": "Integrações → Mobile",
        "linha": 225,
        "ancora": "s-165",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "capturas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Situação da integração e instruções. Aplicativo Android e QR Code nas telas de cliente, produto, funcionário e usuário. A tela descreve envio de imagem para o cadastro correspondente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-166",
        "titulo": "Dados principais",
        "linha": 233,
        "ancora": "s-166",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Razão social, indicador de matriz, fantasia, identificação, dados de endereço, cidade, CNAE, regime e outras informações."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-167",
        "titulo": "Declaração de Dívida",
        "linha": 234,
        "ancora": "s-167",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configuração do documento emitido a partir de rotinas financeiras. Detalhes das condições de impressão ficaram pendentes."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-168",
        "titulo": "Termo de Garantia",
        "linha": 235,
        "ancora": "s-168",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Parâmetros do termo e seletor de validade com opção de um ano. A venda encaminha a esta aba antes de emitir o termo."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-169",
        "titulo": "Ordem de Serviço",
        "linha": 236,
        "ancora": "s-169",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configuração da página, leitura de receita por IA, comportamento da O.S., obrigatoriedade de informações, recorte de lente e vínculo com Tipo/Etapas."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-170",
        "titulo": "Documentos Fiscais",
        "linha": 237,
        "ancora": "s-170",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "config-fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Certificado digital, dados do contador, padrão fiscal de fallback, operação interna e interestadual, CFOP, ICMS e ICMS substituição tributária."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-171",
        "titulo": "NF-e",
        "linha": 238,
        "ancora": "s-171",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "config-fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ambientes de homologação e produção, informações adicionais, DANFE normal/retrato e envio de e-mail."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-172",
        "titulo": "NFC-e",
        "linha": 239,
        "ancora": "s-172",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "config-fiscal",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ambientes de homologação e produção, informações adicionais, DANFE NFC-e e envio de e-mail."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-173",
        "titulo": "Impressora",
        "linha": 240,
        "ancora": "s-173",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Aba de parâmetros de impressão. Detalhe dos dispositivos e formatos ficou pendente."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-174",
        "titulo": "SMS",
        "linha": 241,
        "ancora": "s-174",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Aba de parâmetros do canal da empresa. Modelos, eventos e campanhas ficam em Marketing."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-175",
        "titulo": "Compras",
        "linha": 242,
        "ancora": "s-175",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Política de preço, estoque negativo e diferença de ICMS no custo. Relaciona-se ao cálculo da entrada de produtos."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-176",
        "titulo": "Vendas",
        "linha": 243,
        "ancora": "s-176",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Parâmetros da venda e seleção de categoria financeira."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-177",
        "titulo": "Orçamentos",
        "linha": 244,
        "ancora": "s-177",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Parâmetros do módulo de orçamento. A obrigatoriedade de telefone foi confirmada no formulário da loja."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-178",
        "titulo": "Contas a pagar",
        "linha": 245,
        "ancora": "s-178",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações de comportamento do contas a pagar."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-179",
        "titulo": "Contas a receber",
        "linha": 246,
        "ancora": "s-179",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações do contas a receber e seletor de formato com opção Detalhado."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-180",
        "titulo": "Financeiro",
        "linha": 247,
        "ancora": "s-180",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Controle de cheques por status, data de crédito ou depósito e contas ligadas ao pagamento em cheque."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-181",
        "titulo": "Produtos",
        "linha": 248,
        "ancora": "s-181",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configuração de transferência, formato de impressão e geração de etiquetas. A aba informa que as escolhas valem para a rede."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-182",
        "titulo": "Segurança",
        "linha": 249,
        "ancora": "s-182",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Política de troca de senha, prazo de validade e Forçar Redefinição."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      },
      {
        "id": "S-183",
        "titulo": "Cadastro de clientes",
        "linha": 250,
        "ancora": "s-183",
        "arquivo": "Sistemas/Analises/oticas/ssotica/inventario.md",
        "rota": "lojas",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Informações obrigatórias da pessoa física por rede e parâmetros de limite de crédito."
        ],
        "evidencia": "Observado na interface · campos agrupados no inventário"
      }
    ],
    "recorrentes": [],
    "lacunas": [],
    "complementos": [
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 34
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "**Evidência.** Executado indica que a gravação ou o efeito foi conferido em uma tela posterior. Observado indica que a tela, o comando ou a configuração foi aberto. Uma previsão de valores fica identificada como prévia até o lançamento correspondente.",
        "linha": 36
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fluxo | Pré-requisitos e passos | Resultado verificado |",
        "linha": 38
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|---|",
        "linha": 39
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Ativação → painel | Completar o cadastro de teste e abrir o aplicativo. | Sessão autenticada e painel de avaliação observados. A etapa entre o envio e a ativação foi concluída pelo usuário. [Painel](inventario.md#s-01) |",
        "linha": 40
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Produto → filial → preço e disponibilidade | Novo Produto → informar referência, preencher nome, unidade, grupo e grife → ativar a loja → custo, preço e saldo → salvar. | Com a grife vazia, o sistema bloqueou a gravação. Após selecionar uma grife, a armação apareceu no catálogo com cinco unidades. Custo R$ 40 e preço R$ 100 produziram lucro de R$ 60 e 150% sobre o custo. [Produtos](inventario.md#produtos-e-promoções) |",
        "linha": 41
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Cliente → receita → O.S. | Nome do cliente → cadastrar receita na ficha → preencher grade → abrir nova O.S. → buscar cliente → escolher receita anterior. | O cadastro aceitou o cliente só com o nome na configuração da loja testada. A ficha contou uma receita. Ela apareceu na O.S. com a data de registro e a validade cadastrada. [Clientes](inventario.md#clientes-e-receitas) · [O.S.](inventario.md#ordens-de-serviço) |",
        "linha": 42
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Medidas → cálculo → histórico da O.S. | Informar aro 52, ponte 18 e maior diagonal 57 → salvar → incluir ocorrência pela linha da O.S. | Aro + ponte foi calculado em 70 e exibido em campo bloqueado para edição. A O.S. abriu a prévia de impressão e a ocorrência gravada reapareceu no histórico da edição. [O.S.](inventario.md#ordens-de-serviço) |",
        "linha": 43
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| O.S. → reserva → venda → caixa | Incluir duas unidades na O.S. de R$ 200 → Vender → conferir cliente e item importados → adicionar Dinheiro, R$ 200 → Receber → Salvar. | Cinco unidades no catálogo antes da O.S. Após a O.S., a posição exibiu **Em OS 2** e **Est. Atual 3**. Após a venda, **Em OS 0**, **Est. Atual 3** e **Vendas Período 2**. A ficha do cliente passou a mostrar a O.S. como **Entregue** e **Vendida**. O caixa registrou entrada de R$ 200 e a venda ofereceu prévia dos documentos. [Vendas](inventario.md#vendas-e-pós-venda) · [Estoque](inventario.md#estoque-compras-e-inventário) · [Caixa](inventario.md#financeiro-e-documentos-fiscais) |",
        "linha": 44
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → pós-venda | Na linha da venda, escolher Gerar Pós-Venda. Conferir a ação substituta e abrir Venda Mais → Pós-Venda. | A linha passou a exibir Ver Pós-Venda. A primeira etapa do quadro mostrou uma tarefa futura. A configuração oferece criação manual ou automática, base na venda ou entrega e escolha de responsável. [Pós-Venda](inventario.md#vendas-e-pós-venda) |",
        "linha": 45
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Orçamento → validação do contato | Novo Orçamento → vincular cliente → incluir produto e conferir total → Salvar. | A armação foi incluída com o preço de R$ 100. O sistema exigiu telefone de contato para avançar. A gravação e a conversão do orçamento ficaram pendentes. [Orçamentos](inventario.md#orçamentos) |",
        "linha": 46
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Conta a receber → parcelas → baixa parcial | Criar título de R$ 120 em duas parcelas mensais → abrir baixa da primeira → registrar R$ 30 em dinheiro → adicionar diferença à próxima parcela → salvar. | O filtro inicial mostrou somente a primeira parcela de R$ 60. Sem filtro de período, apareceram as duas. A baixa mostrou diferença de R$ 30, recalculou a segunda parcela para R$ 90, abriu a prévia do comprovante e deixou uma parcela de R$ 90 em aberto no crediário do cliente. A interface oferece também nova parcela e distribuição do saldo. [Contas a receber](inventario.md#financeiro-e-documentos-fiscais) |",
        "linha": 47
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fornecedor → compra → estoque → contas a pagar | Selecionar fornecedor padrão → informar dados do documento e incluir três unidades a R$ 150 → informar título em parcela única → salvar → Lançar estoque → Lançar Contas a Pagar. | A gravação rejeitou total de itens 0 para uma linha incluída. Com os totais corrigidos, a compra foi gravada como Pedido. Os dois lançamentos exigiram confirmações separadas. Depois, a posição exibiu seis unidades, custo unitário R$ 50, duas vendidas e três compradas no período. O contas a pagar exibiu R$ 150 em aberto. [Entrada de Produtos](inventario.md#estoque-compras-e-inventário) · [Contas a pagar](inventario.md#financeiro-e-documentos-fiscais) |",
        "linha": 48
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Estoque → seleção do universo → contagem → conferência → atualização | Filtrar o produto em Novo Inventário → identificar a contagem → contar seis unidades → Conferir Contagem → Concluir e atualizar estoque. | A conferência mostrou um produto com estoque e contagem iguais. O sistema confirmou a conclusão. O resumo final apresentou seis unidades e estoque avaliado em R$ 300. [Inventário](inventario.md#estoque-compras-e-inventário) |",
        "linha": 49
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Campanha → público → previsão → mensagem | Empresa ou rede → filtro opcional → recalcular público → Avançar → escolher mensagem e momento. | A previsão mostrou zero clientes com telefone elegível. Com um filtro incompleto, o sistema exigiu o critério. Sem o filtro incompleto, o avanço criou rascunho. A etapa seguinte exibe Agora ou Agendar, data, hora e criação ou seleção do modelo. [Marketing](inventario.md#marketing) |",
        "linha": 50
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "### Dependências e estados observados",
        "linha": 52
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Processo | Cadeia de dependências | Limite da evidência |",
        "linha": 54
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|---|",
        "linha": 55
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda direta, desconto e pagamento | Empresa e funcionário → item disponível para a empresa → cliente → forma de pagamento → valor recebido → comprovante e movimento. | Venda originada da O.S. executada. Campos de desconto, acréscimo, parcelamento, vencimento, autorização e cashback observados. Reversão, divisão em meios, cartão e cheque ficaram em leitura. |",
        "linha": 56
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Lentes, receita e laboratório | Grupo e tipo de lente → grade de dioptrias e medidas → receita por olho → O.S. → laboratório ou montagem na loja. Configurações por tipo de O.S. e empresa afetam campos obrigatórios, fases e vias. | Receita e O.S. executadas. Grade multifocal, monofocal e de contato observadas. Leitura automática de arquivo e pedido externo de laboratório ficaram em leitura. |",
        "linha": 57
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fiscal | Emitente, contador, certificado, ambiente, série e numeração → NCM, CEST, CFOP e ICMS do grupo ou produto → tipo de nota → emitir e acompanhar status. | Configurações, opções de nota, inutilização e listas de status observadas. A emissão e a inutilização ficaram sem teste operacional. |",
        "linha": 58
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Cobrança e conciliação | Empresa → conta ou convênio de cobrança → título ou cartões → remessa, retorno, antecipação ou conciliação. | Retornos exige cobrança bancária selecionada para importar arquivo. A lista de cartões cruza venda, O.S. e baixa. Integração bancária e movimentação externa ficaram sem teste operacional. |",
        "linha": 59
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Integração Zeiss | Fornecedor e integração ativa → pedido faturado → parâmetros de boleto no contas a pagar → acompanhamento no Pagamento de Pedidos. | Acesso a Pedidos Faturados direcionou à configuração. A fila de pagamento expõe aguardando fechamento, aguardando pagamento e pago. A integração permaneceu em leitura. |",
        "linha": 60
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Importação e rastreabilidade | Escolher modelo ou arquivo → importar clientes, produtos, compras ou contas → verificar histórico e retenção. | A tela de produtos informa download por 12 meses. XML é aceito na entrada de compras. Contas a pagar informa Excel, LibreOffice Calc, CSV e XML. A execução com arquivos ficou pendente. |",
        "linha": 61
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Comissões e metas | Funcionário, forma de pagamento ou grupo → percentual e data-base → equipe/gerente quando aplicável → relatório. Meta de loja e de funcionário alimenta evolução. | Parâmetros e destinos observados. O relatório geral encaminhou à parametrização inicial. A fila de Atendimentos informou o PIN do vendedor como pré-requisito. |",
        "linha": 62
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Troca e retorno ao estoque | Venda → Iniciar troca → itens e crédito → acompanhamento por utilização. | A lista da venda oferece o início da troca. O relatório de produtos vendidos informa que o item devolvido retorna ao estoque e sai do relatório. O efeito ficou sem confirmação em registro de teste. |",
        "linha": 63
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Permissões e documentos por filial | Empresa → modelo ou grupo de permissões → usuário e lojas → permissões por área. Configuração da loja alimenta vias de O.S., termo de garantia e declaração de dívida. | Formulários observados. Criação de usuários, convites e alteração de permissões ficaram em leitura. |",
        "linha": 64
      }
    ]
  },
  {
    "id": "vizum",
    "nome": "Vizum",
    "fonte": "Sistemas/Analises/oticas/vizum/analise.md",
    "telas": [
      {
        "id": "P-01",
        "titulo": "Criar conta no Visum",
        "linha": 18,
        "ancora": "p-01",
        "campos": [
          {
            "rotulo": "Nome",
            "tipo": "texto",
            "obrigatorio": "A confirmar em submissão",
            "formato": "Nome completo",
            "linha": 28
          },
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "A confirmar em submissão",
            "formato": "Endereço de e-mail",
            "linha": 29
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "A confirmar em submissão",
            "formato": "Conteúdo mascarado",
            "linha": 30
          },
          {
            "rotulo": "Confirmar Senha",
            "tipo": "password",
            "obrigatorio": "A confirmar em submissão",
            "formato": "Repete a senha",
            "linha": 31
          }
        ],
        "acoes": [
          "Criar Conta",
          "Entrar"
        ],
        "colunas": [],
        "secoes": [
          "Cadastro"
        ],
        "capturas": [
          "capturas/P-01.jpg"
        ],
        "secoesLinha": 22,
        "acoesLinha": 24,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-02",
        "titulo": "Entrar no Visum",
        "linha": 37,
        "ancora": "p-02",
        "campos": [
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "Solicitado para entrar",
            "formato": "E-mail da conta",
            "linha": 47
          },
          {
            "rotulo": "Senha",
            "tipo": "password",
            "obrigatorio": "Solicitado para entrar",
            "formato": "Senha da conta",
            "linha": 48
          },
          {
            "rotulo": "Botão ao lado da senha",
            "tipo": "botão sem rótulo textual",
            "obrigatorio": "Opcional",
            "formato": "Controle observado ao lado do campo de senha",
            "linha": 49
          }
        ],
        "acoes": [
          "Entrar",
          "Esqueceu sua senha?",
          "Criar conta"
        ],
        "colunas": [],
        "secoes": [
          "Acesso"
        ],
        "capturas": [
          "capturas/P-02.jpg"
        ],
        "secoesLinha": 41,
        "acoesLinha": 43,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-03",
        "titulo": "Esqueceu sua senha?",
        "linha": 55,
        "ancora": "p-03",
        "campos": [
          {
            "rotulo": "Email",
            "tipo": "email",
            "obrigatorio": "Solicitado para enviar",
            "formato": "E-mail da conta",
            "linha": 65
          }
        ],
        "acoes": [
          "Enviar Link de Redefinição",
          "Voltar para o login"
        ],
        "colunas": [],
        "secoes": [
          "Recuperação de acesso"
        ],
        "capturas": [
          "capturas/P-03.jpg"
        ],
        "secoesLinha": 59,
        "acoesLinha": 61,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-04",
        "titulo": "Central de Ajuda",
        "linha": 71,
        "ancora": "p-04",
        "campos": [
          {
            "rotulo": "Pergunte qualquer coisa",
            "tipo": "campo de consulta",
            "obrigatorio": "A confirmar",
            "formato": "Sugestões sobre vendas, clientes, agenda, fiscal, estoque, equipe e Kanban",
            "linha": 83
          }
        ],
        "acoes": [
          "Abrir guia",
          "Selecionar pergunta sugerida"
        ],
        "colunas": [],
        "secoes": [
          "Guias populares",
          "Tópicos por área"
        ],
        "capturas": [
          "capturas/P-04.jpg"
        ],
        "secoesLinha": 75,
        "acoesLinha": 77,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-05",
        "titulo": "Planos",
        "linha": 89,
        "ancora": "p-05",
        "campos": [
          {
            "rotulo": "Mensal / Anual",
            "tipo": "seleção de ciclo",
            "obrigatorio": "Opcional",
            "formato": "Mensal exibido inicialmente",
            "linha": 101
          }
        ],
        "acoes": [
          "Mensal",
          "Anual",
          "Iniciar Teste Grátis (30 dias)"
        ],
        "colunas": [],
        "secoes": [
          "Básico",
          "Profissional",
          "Enterprise",
          "Perguntas frequentes"
        ],
        "capturas": [
          "capturas/P-05.jpg"
        ],
        "secoesLinha": 93,
        "acoesLinha": 95,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-06",
        "titulo": "Apresentação e exemplos",
        "linha": 107,
        "ancora": "p-06",
        "campos": [],
        "acoes": [
          "Solicitar demo",
          "Abrir recurso",
          "Iniciar teste"
        ],
        "colunas": [],
        "secoes": [
          "Pedidos",
          "Produção",
          "Portal do cliente",
          "Recursos",
          "Planos"
        ],
        "capturas": [
          "capturas/P-06.jpg"
        ],
        "secoesLinha": 111,
        "acoesLinha": 113,
        "evidencia": "Observado na interface"
      },
      {
        "id": "P-07",
        "titulo": "Verifique seu Email",
        "linha": 121,
        "ancora": "p-07",
        "campos": [],
        "acoes": [
          "Reenviar Email de Verificação",
          "Voltar para Login"
        ],
        "colunas": [],
        "secoes": [
          "Endereço de destino do e-mail",
          "Link válido por 24 horas"
        ],
        "capturas": [],
        "secoesLinha": 125,
        "acoesLinha": 127,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-01",
        "titulo": "Escolha de plano após a verificação",
        "linha": 139,
        "ancora": "s-01",
        "campos": [
          {
            "rotulo": "Ciclo de cobrança",
            "tipo": "alternância",
            "obrigatorio": "Opcional",
            "formato": "Mensal ou Anual",
            "linha": 151
          },
          {
            "rotulo": "Plano",
            "tipo": "seleção",
            "obrigatorio": "Para iniciar teste",
            "formato": "Básico, Profissional ou Enterprise",
            "linha": 152
          }
        ],
        "acoes": [
          "Mensal",
          "Anual",
          "Iniciar Teste Grátis (30 dias)",
          "O que é o Visum?",
          "Pra quem é o Visum?",
          "Como os relatórios de IA funcionam?",
          "Qual o tempo médio de suporte?",
          "O que são insights semanais?",
          "Consigo mudar o plano depois?",
          "Consigo exportar meus dados?",
          "Consigo importar meus dados?"
        ],
        "colunas": [],
        "secoes": [
          "Escolha o Plano Ideal para sua Ótica",
          "Perguntas Frequentes",
          "O que é o Visum?",
          "Pra quem é o Visum?",
          "Como os relatórios de IA funcionam?",
          "Qual o tempo médio de suporte?",
          "O que são insights semanais?",
          "Consigo mudar o plano depois?",
          "Consigo exportar meus dados?",
          "Consigo importar meus dados?"
        ],
        "capturas": [
          "capturas/S-01.jpg"
        ],
        "secoesLinha": 143,
        "acoesLinha": 145,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-02",
        "titulo": "Teste Profissional · Checkout com cartão",
        "linha": 158,
        "ancora": "s-02",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "e-mail",
            "obrigatorio": "Somente leitura",
            "formato": "Preenchido com o e-mail confirmado",
            "linha": 170
          },
          {
            "rotulo": "Número do cartão",
            "tipo": "cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Cartão para ativação",
            "linha": 171
          },
          {
            "rotulo": "Validade",
            "tipo": "data de validade do cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Mês/ano",
            "linha": 172
          },
          {
            "rotulo": "Código de segurança",
            "tipo": "código do cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Campo de segurança",
            "linha": 173
          },
          {
            "rotulo": "Nome no cartão",
            "tipo": "texto",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Titular do cartão",
            "linha": 174
          },
          {
            "rotulo": "País",
            "tipo": "seleção",
            "obrigatorio": "A confirmar",
            "formato": "Dados de cobrança",
            "linha": 175
          }
        ],
        "acoes": [
          "Voltar",
          "Iniciar teste",
          "Apple Pay",
          "Link",
          "Salvar as minhas informações para checkout mais rápido"
        ],
        "colunas": [],
        "secoes": [
          "LORRAM DESENVOLVIMENTO DE SISTEMAS LTDA",
          "Testar Plano Pro"
        ],
        "capturas": [],
        "secoesLinha": 162,
        "acoesLinha": 164,
        "evidencia": "Observado na interface"
      },
      {
        "id": "S-03",
        "titulo": "Teste Básico · Checkout com cartão",
        "linha": 179,
        "ancora": "s-03",
        "campos": [
          {
            "rotulo": "E-mail",
            "tipo": "e-mail",
            "obrigatorio": "Somente leitura",
            "formato": "Preenchido com o e-mail confirmado",
            "linha": 191
          },
          {
            "rotulo": "Número do cartão",
            "tipo": "cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Cartão para ativação",
            "linha": 192
          },
          {
            "rotulo": "Validade",
            "tipo": "data de validade do cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Mês/ano",
            "linha": 193
          },
          {
            "rotulo": "Código de segurança",
            "tipo": "código do cartão",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Campo de segurança",
            "linha": 194
          },
          {
            "rotulo": "Nome no cartão",
            "tipo": "texto",
            "obrigatorio": "Exigido pelo checkout",
            "formato": "Titular do cartão",
            "linha": 195
          },
          {
            "rotulo": "País",
            "tipo": "seleção",
            "obrigatorio": "A confirmar",
            "formato": "Dados de cobrança",
            "linha": 196
          }
        ],
        "acoes": [
          "Voltar",
          "Iniciar teste",
          "Apple Pay",
          "Link",
          "Salvar as minhas informações para checkout mais rápido"
        ],
        "colunas": [],
        "secoes": [
          "Teste Básico",
          "30 dias grátis"
        ],
        "capturas": [
          "capturas/S-03.jpg"
        ],
        "secoesLinha": 183,
        "acoesLinha": 185,
        "evidencia": "Observado na interface"
      },
      {
        "id": "D-01",
        "titulo": "Onboarding e painel inicial",
        "linha": 208,
        "ancora": "d-01",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Entrar após verificação do e-mail",
          "Organização, visão de vendas, agenda, atividade recente e indicadores",
          "A ajuda condiciona a entrada no painel à verificação. A tela fica pendente de teste.",
          "[Vizum](https://vizum.app/help-center/primeiros-passos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-02",
        "titulo": "Configurar a ótica",
        "linha": 209,
        "ancora": "d-02",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Assistente após login",
          "Nome da ótica, endereço, dados de contato e plano",
          "Organização é a base para a equipe e o escopo da loja. Etapas e obrigatoriedade aguardam a primeira sessão.",
          "[Vizum](https://vizum.app/help-center/inicio-rapido)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-03",
        "titulo": "Lista e cadastro de clientes",
        "linha": 210,
        "ancora": "d-03",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes → Novo Cliente",
          "Nome, telefone e e-mail mencionados; busca, colunas e campos adicionais a confirmar",
          "Cadastro pode anteceder venda ou ser aberto a partir dela.",
          "[Vizum](https://vizum.app/help-center/inicio-rapido)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-04",
        "titulo": "Histórico e receitas do cliente",
        "linha": 211,
        "ancora": "d-04",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Clientes → histórico e receitas",
          "Histórico de compras, receitas e vínculo com cliente; campos específicos do editor na ficha a confirmar",
          "O índice aponta guias separados, atualmente com HTTP 404. A grade da venda é uma fonte distinta para campos de lente.",
          "[Vizum](https://vizum.app/help-center/primeiros-passos)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-05",
        "titulo": "Novo agendamento",
        "linha": 212,
        "ancora": "d-05",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agendamentos → Novo Agendamento",
          "Cliente novo ou existente, data, horário, tipo de exame e observações",
          "O resultado do exame pode ser vinculado a uma nova venda para reaproveitar especificações de lentes.",
          "[Vizum](https://vizum.app/help-center/agendar-consulta)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-06",
        "titulo": "Calendário",
        "linha": 213,
        "ancora": "d-06",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agendamentos → calendário",
          "Dia, semana e mês; agendamentos da ótica",
          "Alternar a visualização muda o agrupamento do mesmo conjunto. Campos do editor de disponibilidade seguem pendentes.",
          "[Vizum](https://vizum.app/help-center/agendar-consulta)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-07",
        "titulo": "Lista de exames",
        "linha": 214,
        "ancora": "d-07",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agendamentos → Lista de Exames",
          "Cliente, data, hora, observações do profissional e status agendado, realizado ou cancelado",
          "Ao concluir o exame, verificar como a seleção chega à venda e quais dados são reaproveitados.",
          "[Vizum](https://vizum.app/help-center/agendar-consulta)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-08",
        "titulo": "Horários e fila",
        "linha": 215,
        "ancora": "d-08",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Agendamentos → horários ou fila do dia",
          "Horário disponível, ordem de chegada e situação de atendimento",
          "Funções anunciadas. Etiquetas, campos de edição e regras de conflito precisam de observação.",
          "[Vizum](https://vizum.app/landing/features/appointments)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-09",
        "titulo": "Lista de pedidos e vendas",
        "linha": 221,
        "ancora": "d-09",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → Pedidos",
          "Colunas ilustradas OS, Data, Status, Cliente e Valor; histórico citado",
          "Conferir filtros, detalhe e variantes de listagem no painel. Ilustração cita montagem, pronto, entregue e cancelado.",
          "[Vizum](https://vizum.app/landing/features/sales)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-10",
        "titulo": "Nova venda e orçamento",
        "linha": 222,
        "ancora": "d-10",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → Nova Venda",
          "Cliente novo ou existente, armação de estoque ou nova, marca, modelo, cor e valor; lente, material, tratamentos, esférico, cilíndrico, eixo e adição",
          "Tipo de lente inclui monofocal, bifocal e progressiva. O fornecedor descreve o fluxo desde o orçamento, com campos próprios de orçamento ainda a confirmar.",
          "[Vizum](https://vizum.app/help-center/criar-venda)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-11",
        "titulo": "Registrar pagamentos",
        "linha": 223,
        "ancora": "d-11",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Nova Venda → pagamento",
          "Dinheiro, Pix, crédito parcelável, débito e boleto; possibilidade de dividir entre formas",
          "Confirmar valor e número de parcelas no painel. A ajuda descreve estado pendente enquanto aguarda pagamento.",
          "[Vizum](https://vizum.app/help-center/criar-venda)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-12",
        "titulo": "Detalhe e documentos da venda",
        "linha": 224,
        "ancora": "d-12",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Vendas → pedido → documentos",
          "Informações do pedido, status, ordem de serviço, recibo e NFS-e",
          "A OS e o recibo são saídas citadas; a documentação descreve uma sequência de pendente, em produção, pronto e entregue.",
          "[Vizum](https://vizum.app/help-center/criar-venda)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-13",
        "titulo": "Kanban de produção",
        "linha": 225,
        "ancora": "d-13",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ferramentas → Controle de Produção",
          "Cartão da OS, tags, etapa e contagem; exemplos Aguardando lentes, Montagem, Conferência e Pronto",
          "Arraste entre etapas e filtros por laboratório são anunciados. Confirmar permissões e transições bloqueadas.",
          "[Vizum](https://vizum.app/landing/features/production-control)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-14",
        "titulo": "Métricas e etiquetas de produção",
        "linha": 226,
        "ancora": "d-14",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Controle de Produção → visão geral",
          "Etapa, tempo médio, gargalos, finalizações e etiquetas personalizadas",
          "As métricas resumem o quadro e seus atrasos. Formulário de etiquetas aguarda sessão de teste.",
          "[Vizum](https://vizum.app/landing/features/production-control)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-15",
        "titulo": "Portal do cliente",
        "linha": 227,
        "ancora": "d-15",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Link associado à OS",
          "Número do pedido, cliente e situação; etapas publicadas ao cliente",
          "A apresentação ilustra atualização do andamento. Verificar criação do link e campos que a loja publica.",
          "[Vizum](https://vizum.app/landing/features/production-control)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-16",
        "titulo": "Cadastro de armação",
        "linha": 228,
        "ancora": "d-16",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → Armações → Nova Armação",
          "Marca, modelo, cor, material, aro, ponte, haste, preços de custo e venda e quantidade",
          "A retirada da venda afeta o saldo, conforme a ajuda. Confirmar unidades e campos obrigatórios.",
          "[Vizum](https://vizum.app/help-center/gerenciar-estoque)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-17",
        "titulo": "Cadastro de lente",
        "linha": 229,
        "ancora": "d-17",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → Lentes → Nova Lente",
          "Tipo, material, tratamentos e valores; grau e fornecedor na organização de estoque anunciada",
          "A lista de opções é reaproveitada nas vendas e pedidos quando o cadastro estiver vinculado.",
          "[Vizum](https://vizum.app/help-center/gerenciar-estoque)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-18",
        "titulo": "Movimentos e alertas",
        "linha": 230,
        "ancora": "d-18",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → ajuste ou histórico",
          "Entrada/saída, quantidade, limite de estoque baixo e histórico",
          "A ajuda cita atualização de estoque ao vender e ajustes manuais. Conferir tratamento de cancelamento e devolução.",
          "[Vizum](https://vizum.app/help-center/gerenciar-estoque)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-19",
        "titulo": "Pedido de lentes",
        "linha": 231,
        "ancora": "d-19",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Ferramentas → Pedido de Lentes",
          "Fornecedor, pedido, situação e itens; campos específicos de envio a confirmar",
          "Guia geral descreve pedido a fornecedor e acompanhamento. O artigo específico retorna 404; vínculo exato com a venda e o Kanban está pendente.",
          "[Vizum](https://vizum.app/help-center/gerenciar-estoque)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-20",
        "titulo": "Relatórios de estoque",
        "linha": 232,
        "ancora": "d-20",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Estoque → relatórios",
          "Mais vendidos, estoque por categoria, valor total e estoque baixo",
          "Informações documentadas; período, filtros e ações de exportação precisam ser conferidos.",
          "[Vizum](https://vizum.app/help-center/gerenciar-estoque)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-21",
        "titulo": "Controle de caixa e movimentos",
        "linha": 238,
        "ancora": "d-21",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Caixa",
          "Entradas de venda, saídas manuais e fechamento citados; campos e regras aguardam observação",
          "A página oficial marca o controle de caixa como “Em breve” e descreve a rotina na mesma página. Verificar se o teste tem caixa e quais ações estão liberadas.",
          "[Vizum](https://vizum.app/landing/features/cash-control)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-22",
        "titulo": "Emissão fiscal",
        "linha": 239,
        "ancora": "d-22",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Venda → gerar nota",
          "Venda, itens, tomador, código do serviço, valor, ISS e valor líquido na ilustração de NFS-e",
          "A oferta diferencia NF-e de mercadoria e NFS-e de serviço. A vinculação automática é anunciada; verificar plano, dados obrigatórios e ambiente antes de reproduzir.",
          "[Vizum](https://vizum.app/landing/features/nfe)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-23",
        "titulo": "Lista fiscal e configuração",
        "linha": 240,
        "ancora": "d-23",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Fiscal → notas e configurações",
          "Data, tomador, valor e situação na amostra de NFS-e; campos de configuração a confirmar",
          "Guias específicos retornam 404. Certificado, tributos, condições de envio e cancelamento dependem de observação.",
          "[Vizum](https://vizum.app/landing/features/nfe)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-24",
        "titulo": "Painel, resumos e relatórios",
        "linha": 241,
        "ancora": "d-24",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Dashboard ou Relatórios",
          "Período, vendas, despesas, lucro, ticket, produção, tendências e desempenho da equipe",
          "Resumos e comparativos entre períodos são anunciados. A ajuda lista relatórios Geral, Vendas, Clientes e Equipe, cujos guias específicos retornam 404.",
          "[Vizum](https://vizum.app/landing/features/insights)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-25",
        "titulo": "Equipe e convite",
        "linha": 242,
        "ancora": "d-25",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Equipe → Convidar Membro",
          "E-mail, papel e permissões iniciais",
          "Ação envia convite e cria possibilidade de acesso; precisa de destinatário de teste.",
          "[Vizum](https://vizum.app/help-center/permissoes-de-usuario)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-26",
        "titulo": "Permissões por módulo",
        "linha": 243,
        "ancora": "d-26",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configurações → Equipe → membro",
          "Proprietário, administrador e permissões de clientes, vendas, agendamentos e estoque",
          "Confirmar diferença entre papéis fixos e permissões personalizadas, menus visíveis e alcance de dados por unidade.",
          "[Vizum](https://vizum.app/help-center/permissoes-de-usuario)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-27",
        "titulo": "Gestão multióticas",
        "linha": 244,
        "ancora": "d-27",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Painel por unidade ou consolidado",
          "Unidade, vendas, estoque, equipe, financeiro e comparativos",
          "O número de unidades depende do plano. Transferências de estoque entre lojas e seu formulário seguem a confirmar.",
          "[Vizum](https://vizum.app/landing/features/multi-store)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-28",
        "titulo": "Assistente de IA",
        "linha": 245,
        "ancora": "d-28",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Assistente IA",
          "Pergunta em texto, contexto, respostas e relatório sugerido",
          "Oferta descreve consultas de vendas, estoque, clientes e produção. Conferir recorte de unidade, cotas e ações disponíveis.",
          "[Vizum](https://vizum.app/landing/features/ai-assistant)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-29",
        "titulo": "WhatsApp e modelos de aviso",
        "linha": 246,
        "ancora": "d-29",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Integração WhatsApp",
          "Texto, destinatários pretendidos, momento de envio, modelo e evento",
          "Modelos de consulta e pedido pronto, lembretes, feedback e consulta da própria loja via IA são anunciados. Testar evento e prévia antes de qualquer envio externo.",
          "[Vizum](https://vizum.app/landing/features/whatsapp)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-30",
        "titulo": "Lembretes financeiros e pós-venda",
        "linha": 247,
        "ancora": "d-30",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Lembretes ou assistente",
          "Vencimento, data do aviso, valor, estado e lembrete de pedido/exame",
          "A apresentação descreve criar, alterar e cancelar o lembrete, além de associar boletos e despesas ao vencimento.",
          "[Vizum](https://vizum.app/landing/features/reminders)"
        ],
        "evidencia": "Descrição documentada"
      },
      {
        "id": "D-31",
        "titulo": "Assinatura e plano",
        "linha": 248,
        "ancora": "d-31",
        "campos": [],
        "acoes": [],
        "colunas": [],
        "capturas": [],
        "secoes": [],
        "descricao": [
          "Configuração inicial ou assinatura",
          "Plano e ciclo mensal/anual; limites de óticas, usuários e acesso a módulos",
          "A oferta anuncia teste de 30 dias. Estoque, NFS-e e Kanban constam no Profissional; a API dedicada aparece no Enterprise.",
          "[Vizum](https://vizum.app/landing/pricing)"
        ],
        "evidencia": "Descrição documentada"
      }
    ],
    "recorrentes": [],
    "lacunas": [
      {
        "texto": "**Ativação do plano** · Os testes dos planos Básico e Profissional abriram checkout Stripe. O fluxo solicitou dados de cartão e mostrou cobrança mensal após o teste. Foram conferidas as etapas até o checkout, conforme a condição de testar sem cadastrar cartão. [Profissional](#s-02) · [Básico](#s-03)",
        "linha": 302
      },
      {
        "texto": "**Demonstração pública** · O link oficial Solicitar demo respondeu HTTP 404 na conferência. O acesso operacional depende de uma demonstração ou ativação de teste que o fornecedor disponibilize sem cartão. [Caminho da demonstração](https://vizum.app/landing/request-demo)",
        "linha": 303
      },
      {
        "texto": "**Campos e efeitos operacionais** · A conferência de navegação, do vínculo entre venda e pedido de lentes, do caixa, do Kanban e dos demais registros depende do painel autenticado com teste ativo.",
        "linha": 304
      }
    ],
    "complementos": [
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "## Campos condicionais e validações descritas",
        "linha": 250
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Venda originada de exame",
        "linha": 252
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-05](#d-05), [D-07](#d-07), [D-10](#d-10), [D-11](#d-11). [Agendar Consulta](https://vizum.app/help-center/agendar-consulta) · [Criar Venda](https://vizum.app/help-center/criar-venda).",
        "linha": 254
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 256
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 257
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Cliente | Selecionar ou cadastrar | Exigência exata a confirmar | O guia usa cliente no agendamento e na abertura da venda. |",
        "linha": 258
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Data / Horário / Tipo de exame / Observações | Data, hora e dados do agendamento | Exigência exata a confirmar | O exame passa a aparecer no calendário e na lista por situação. |",
        "linha": 259
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Marca / Modelo / Cor / Valor | Dados da armação | Ao informar uma armação | A armação pode vir do estoque ou ser cadastrada durante a venda. |",
        "linha": 260
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Tipo / Material / Tratamentos | Especificações de lente | Para informar a lente | O guia cita monofocal, bifocal e progressiva como tipos. |",
        "linha": 261
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Esférico / Cilíndrico / Eixo / Adição | Grau da lente | A confirmar na interface | A ajuda descreve os campos no fluxo da venda e o reaproveitamento de dados da consulta vinculada. |",
        "linha": 262
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Forma / Parcelamento | Seleção e número | Conforme a forma escolhida | Crédito admite parcelas. A venda pode dividir o pagamento entre formas. |",
        "linha": 263
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "### Produção, estoque e fiscal",
        "linha": 265
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "Telas relacionadas [D-13](#d-13), [D-16](#d-16), [D-18](#d-18), [D-22](#d-22). [Estoque](https://vizum.app/help-center/gerenciar-estoque) · [Produção](https://vizum.app/landing/features/production-control) · [Fiscal](https://vizum.app/landing/features/nfe).",
        "linha": 267
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Campo ou controle | Tipo | Obrigatoriedade descrita | Formato ou condição |",
        "linha": 269
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "|---|---|---|---|",
        "linha": 270
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Aro / Ponte / Haste | Medidas da armação | A confirmar na interface | Aparecem no guia de cadastro da armação, junto de custo, preço e quantidade. |",
        "linha": 271
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Etapa / Tag / Laboratório | Estado, etiqueta e filtro | Conforme módulo de produção | A apresentação mostra arraste, identificação por tag e busca por laboratório; exigir confirmação na sessão. |",
        "linha": 272
      },
      {
        "secao": "Campos condicionais e validações descritas",
        "texto": "| Tomador / Código do serviço / ISS / Valor líquido | Dados exibidos na NFS-e | Conforme documento e plano | Campos da ilustração fiscal do fornecedor. A edição, a obrigatoriedade e os valores efetivamente herdados ficam pendentes. |",
        "linha": 273
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "## Funções e fluxos combinados",
        "linha": 275
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fluxo | Pré-requisito e origem | Resultado a conferir no destino | Estado do teste |",
        "linha": 277
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|---|---|",
        "linha": 278
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Conta → organização → painel<br>[D-01](#d-01) → [D-02](#d-02) → [D-31](#d-31) | E-mail de teste verificado e configuração inicial. | Conferir nome, endereço, contatos, plano, indicadores e papel efetivo. | Documentado na ajuda. |",
        "linha": 279
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Agendamento → exame → venda<br>[D-05](#d-05) → [D-07](#d-07) → [D-10](#d-10) | Cliente ou cadastro rápido e exame concluído. | Abrir venda vinculada e comparar campos herdados do exame, incluindo as especificações de lente. | Documentado na ajuda. |",
        "linha": 280
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → estoque → OS → produção<br>[D-10](#d-10) → [D-18](#d-18) → [D-12](#d-12) → [D-13](#d-13) → [D-15](#d-15) | Cliente, armação, lente e permissão da loja. | Comparar a quantidade antes/depois, a OS gerada e o cartão no quadro. Observar status da venda, da OS e do portal ao mover o cartão. | Documentado em ajuda e apresentação; gravação pendente. |",
        "linha": 281
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Produção → pedido de lente → laboratório<br>[D-19](#d-19) → [D-13](#d-13) → [D-14](#d-14) | OS e item com fornecedor cadastrado e módulo de estoque/produção liberado. | Identificar se o pedido nasce de venda, OS ou formulário próprio; conferir campos compartilhados e status. | Pedido e filtros anunciados; o vínculo exato aguarda painel. |",
        "linha": 282
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → pagamento → caixa<br>[D-10](#d-10) → [D-11](#d-11) → [D-21](#d-21) | Venda com pagamento misto ou parcelado e módulo de caixa disponível. | Conferir pagamentos, vencimentos e histórico; em caso de cancelamento, conferir se há reversão. | Pagamento documentado; caixa com disponibilidade divergente nas páginas oficiais. |",
        "linha": 283
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Venda → NF-e ou NFS-e<br>[D-12](#d-12) → [D-22](#d-22) → [D-23](#d-23) | Plano, credenciais de homologação e dados fiscais. | Comparar dados herdados, situação, documento de serviço/mercadoria e mensagens de validação. | Integração anunciada; emissão exige ambiente de teste. |",
        "linha": 284
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Produção e agenda → avisos → portal<br>[D-13](#d-13) → [D-05](#d-05) → [D-29](#d-29) → [D-15](#d-15) | Canal de teste e modelo associados ao evento. | Verificar a prévia, os destinatários, a ativação e os dados que o portal expõe. | Documentado na apresentação; disparo a verificar. |",
        "linha": 285
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Loja → equipe → relatórios<br>[D-27](#d-27) → [D-26](#d-26) → [D-24](#d-24) | Organização com segunda unidade e perfil distinto liberados. | Alternar loja e conferir escopo de vendas, estoque, agenda, permissões e relatórios. | Anunciado; depende do plano e da sessão. |",
        "linha": 286
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "### Guias anunciados com HTTP 404",
        "linha": 288
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "Foram encontrados 24 destinos de ajuda com HTTP 404 a partir dos links oficiais. Há seis guias operacionais publicados na central. A seção de recursos e a página comercial fornecem evidência complementar sobre parte dos módulos. A navegação correspondente no painel fica pendente.",
        "linha": 290
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Área | Guias indisponíveis |",
        "linha": 292
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "|---|---|",
        "linha": 293
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Primeiros passos e clientes | [Introdução](https://vizum.app/help-center/introducao), [Solução de Problemas](https://vizum.app/help-center/solucao-de-problemas), [Cadastro](https://vizum.app/help-center/cadastro-de-clientes), [Histórico](https://vizum.app/help-center/historico-de-clientes) e [Receitas](https://vizum.app/help-center/receitas-de-clientes) |",
        "linha": 294
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Vendas e agendamentos | [Pagamentos](https://vizum.app/help-center/pagamentos), [Documentos](https://vizum.app/help-center/documentos-de-venda), [Lista de Exames](https://vizum.app/help-center/lista-de-exames) e [Calendário](https://vizum.app/help-center/calendario) |",
        "linha": 295
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Estoque e produção | [Armações](https://vizum.app/help-center/armacoes), [Lentes](https://vizum.app/help-center/lentes), [Pedidos de Lentes](https://vizum.app/help-center/pedidos-de-lentes), [Controle de Produção](https://vizum.app/help-center/controle-de-producao) e [Kanban](https://vizum.app/help-center/kanban) |",
        "linha": 296
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Fiscal e relatórios | [Emitir Nota](https://vizum.app/help-center/emitir-nfe), [Configurações Fiscais](https://vizum.app/help-center/configuracoes-fiscais) e relatórios [Geral](https://vizum.app/help-center/relatorios-geral), [Vendas](https://vizum.app/help-center/relatorios-vendas), [Clientes](https://vizum.app/help-center/relatorios-clientes) e [Equipe](https://vizum.app/help-center/relatorios-equipe) |",
        "linha": 297
      },
      {
        "secao": "Funções e fluxos combinados",
        "texto": "| Equipe e caixa | [Membros](https://vizum.app/help-center/membros-da-equipe), [Notificações](https://vizum.app/help-center/notificacoes), [Fluxo de Caixa](https://vizum.app/help-center/fluxo-de-caixa) e [Movimentações](https://vizum.app/help-center/movimentacoes) |",
        "linha": 298
      }
    ]
  }
];
