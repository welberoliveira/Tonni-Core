"use strict";

(() => {
  const split = (value = "") => value.split("|").map(text => text.trim()).filter(Boolean);

  function field(value) {
    const [rawLabel, kind = "text"] = value.split("@");
    const required = rawLabel.endsWith("*");
    const label = required ? rawLabel.slice(0, -1) : rawLabel;
    const [type, ...choices] = kind.split("~");
    return { label, required, type, choices };
  }

  function screen(id, title, columns = "", inputs = "", options = {}) {
    return {
      id, title, columns: split(columns), fields: split(inputs).map(field),
      kind: "list", primary: "Novo registro", states: ["Ativo", "Em andamento", "Concluído"],
      samples: [], related: [], actions: [],
      ...options
    };
  }

  const group = (title, icon, pages) => ({ title, icon, pages });
  const segments = [];
  const add = (segment) => segments.push(segment);

  function productAdministration(segment) {
    return [
      group("Administração da empresa", "settings", [
        screen("empresas", "Matriz e filiais", "Unidade|Tipo|Município|Responsável|Situação", "Nome da unidade*|Tipo*@select~Matriz~Filial|Cidade*|UF*|Responsável|Fuso horário@select~America/Sao_Paulo~America/Manaus", {
          icon:"building", adminOnly:true, primary:"Nova filial", note:"Unidades da empresa selecionada neste produto.", related:["usuarios","consolidado"]
        }),
        screen("consolidado", "Indicadores da empresa", "Unidade|Registros do período|Dentro do prazo|Faturamento|Pendências", "", {
          kind:"report", icon:"trend", adminOnly:true, note:"Uma visão da matriz e das filiais autorizadas da empresa.",
          actions:["Prévia de CSV","Prévia de PDF"], related:["relatorios","exportacoes"]
        }),
        screen("usuarios", "Equipe e convites", "Pessoa|Perfil|Unidades autorizadas|Situação", "Nome*|E-mail*@email|Perfil*@select~Administrador~Técnico|Filiais autorizadas*|Mensagem de convite@textarea", {
          icon:"users", adminOnly:true, primary:"Novo convite", related:["papeis","permissoes","convite"]
        }),
        screen("papeis", "Perfis de acesso", "Perfil|Escopo|Descrição|Situação", "", {
          adminOnly:true, samples:["Administrador|Empresa vinculada|Gestão de usuários, filiais e operação|Ativo","Técnico|Filial autorizada|Cadastros e ordens atribuídas|Ativo"], related:["permissoes"]
        }),
        screen("permissoes", "Permissões", "", "Pessoa ou perfil*@select~Administrador~Técnico|Unidade*@select~Matriz|Observação da concessão", {
          kind:"matrix", adminOnly:true, icon:"lock", primary:"Revisar permissões", note:"Concessões do produto e da empresa em uso.",
          rows: ["Cadastros locais","Ordens atribuídas","Relatórios da filial","Aprovação de documentos","Exportação",...(segment.id==="sst"?["Autorização clínica"]:[])],
          actions:["Revisar alteração","Demonstrar revogação"], related:["usuarios","auditoria"]
        }),
        screen("auditoria", "Auditoria", "Evento|Ator|Unidade|Data e hora|Resultado", "", {
          icon:"shield", adminOnly:true, actions:["Prévia de exportação"], related:["permissoes","exportacoes"]
        }),
        screen("integracoes", "Integrações da empresa", "Conector|Escopo|Última atividade|Situação", "Conector*|Unidade autorizada*|Ambiente*@select~Demonstração~Homologação~Produção|Referência fictícia de credencial", {
          icon:"link", kind:"integration", adminOnly:true, primary:"Prévia de configuração",
          states:["Homologação","Configurado","Aguardando"], actions:["Ver retorno de homologação","Ver retentativa"], related:["auditoria"]
        }),
        screen("exportacoes", "Exportações", "Relatório|Formato|Unidade|Situação", "", {
          icon:"file", adminOnly:true, actions:["Ver prévia do arquivo"], related:["consolidado","auditoria"]
        })
      ]),
      group("Conta", "user", [
        screen("selecao", "Selecionar empresa e filial", "", "", {kind:"context", primary:"Abrir ambiente"}),
        screen("login", "Acesse "+segment.short, "", "E-mail de exemplo*@email|Senha de exemplo*@password|Perfil de demonstração*@select~Administrador~Técnico", {
          kind:"auth", primary:"Entrar no ambiente", related:["recuperacao","mfa","convite"]
        }),
        screen("recuperacao", "Recuperar acesso", "", "E-mail de demonstração*@email", {
          kind:"auth", primary:"Ver exemplo de recuperação", related:["login"]
        }),
        screen("mfa", "Verificação em duas etapas", "", "Código de demonstração*", {
          kind:"auth", primary:"Continuar na demonstração", related:["login"]
        }),
        screen("convite", "Aceitar convite", "", "Nome de exemplo*|E-mail de exemplo*@email|Nova senha de exemplo*@password", {
          kind:"auth", primary:"Prévia de aceite", related:["login"]
        }),
        screen("perfil", "Meu perfil", "", "Nome de exibição*|E-mail de exemplo*@email|Telefone@tel|Unidade preferida@select~Matriz|Idioma@select~Português (Brasil)", {
          kind:"form", primary:"Prévia de alteração", related:["seguranca-conta","notificacoes"]
        }),
        screen("seguranca-conta", "Segurança da conta", "Sessão|Dispositivo|Último acesso|Situação", "Método*@select~Aplicativo autenticador~Chave de segurança|Nome do dispositivo", {
          kind:"integration", primary:"Configurar verificação", samples:["Sessão atual|Navegador da empresa|Hoje, 08:30|Ativo","Sessão de campo|Dispositivo de demonstração|Ontem, 17:45|Encerrado"], actions:["Revisar sessão","Demonstrar encerramento"], related:["mfa"]
        }),
        screen("notificacoes", "Notificações", "Assunto|Unidade|Recebido|Situação", "", {
          actions:["Marcar como lidas"], samples:["Aprovação aguardando revisão|Matriz BH|Hoje, 09:24|Pendente","Checklist enviado do campo|Matriz BH|Hoje, 08:51|Conferido"]
        }),
        screen("mapa", "Mapa de telas", "", "", {kind:"catalog", icon:"grid"})
      ]),
      group("Suporte Técnico", "headset", [
        screen("chamados", "Chamados de suporte", "Protocolo|Assunto|Categoria|Prioridade|Atualização|Situação", "", {
          icon:"headset", primary:"Abrir chamado", states:["Aberto","Em atendimento","Resolvido"],
          note:"Acompanhe os chamados da empresa e da filial em uso."
        })
      ])
    ];
  }

  function universal(segment) {
    const title = segment.clientLabel || "Clientes";
    return [
      group("Área de trabalho", "grid", [
        screen("painel", "Visão geral", "", "", {kind: "dashboard", icon: "grid"}),
        screen("fluxo", "Fluxo guiado", "", "", {kind: "guide", icon: "flow"}),
        screen("campo", "Modo de campo", "", "", {kind: "offline", icon: "device", related: ["campo-checklist","campo-fotos","campo-assinatura","campo-status","sincronizacao"]})
      ]),
      group("Dados e relatórios", "users", [
        screen("clientes", title, "Ficha única|Local deste contexto|Vínculo na filial|Situação", "Cliente existente ou nova identificação*|Nome ou razão social*|Documento|Referência no segmento|Nome do contato local|E-mail local@email|Telefone local@tel|Endereço local|Notas do contexto@textarea", {
          primary: "Vincular ou cadastrar", note: "A ficha de identificação é da empresa. Esta tela usa apenas os contatos e endereços locais.",
          samples: [segment.fixture.client+"|"+segment.fixture.place+"|"+segment.short+" · Matriz BH|Ativo", "Mercado Estação|Área de atendimento|"+segment.short+" · Contagem|Ativo"],
          actions: ["Vincular ficha existente","Revisar duplicidade"], related: ["contatos","enderecos"]
        }),
        screen("contatos", "Contatos da filial", "Contato|Cliente|Canal|Situação", "Nome*|Cliente*|Função|E-mail@email|Telefone@tel|Canal preferido@select~E-mail~Telefone", {
          primary: "Novo contato", samples: ["Pessoa responsável|"+segment.fixture.client+"|E-mail|Ativo"], related: ["clientes","enderecos"]
        }),
        screen("enderecos", "Endereços da filial", "Local|Cliente|Cidade|Situação", "Nome do local*|Cliente*|CEP|Logradouro*|Número*|Bairro|Cidade*|UF*", {
          primary: "Novo endereço", samples: [segment.fixture.place+"|"+segment.fixture.client+"|Belo Horizonte|Ativo"], related: ["clientes"]
        }),
        screen("relatorios", "Relatórios do segmento", "Indicador|Filial|Período|Referência", "", {
          kind: "report", metrics: segment.metrics, samples: segment.metrics.map(metric => metric[0]+"|Matriz BH|Novembro de 2026|"+metric[1]),
          note: "Recorte detalhado da filial no segmento atual.", actions: ["Revisar filtros", "Prévia de CSV", "Prévia de PDF"]
        })
      ]),
      group("Configuração", "settings", [
        screen("parametros", "Configuração do segmento", "", "Nome em exibição*|Nome da operação de campo|Logotipo@file|Cor do segmento@color|Descrição para a equipe@textarea", {
          kind: "form", primary: "Revisar configuração", related: ["campos","etapas","aprovacoes","modelos"]
        }),
        screen("campos", "Campos obrigatórios", "Campo|Formulário|Obrigatoriedade|Versão", "Nome do campo*|Formulário*|Tipo*@select~Texto~Número~Seleção~Data~Arquivo|Obrigatório@check|Condição de preenchimento", {
          primary: "Novo campo", samples: ["Responsável|"+segment.job+"|Obrigatório|v.3","Observações de campo|"+segment.job+"|Opcional|v.3"], actions: ["Prévia do formulário", "Comparar versões"], related: ["etapas"]
        }),
        screen("etapas", "Etapas e transições", "Etapa|Próximo destino|Condição|Versão", "Etapa*|Próximo destino*|Responsável|Campo obrigatório|Condição@textarea", {
          kind: "board", primary: "Nova etapa", states: ["Preparação","Execução","Revisão"],
          samples: ["Atribuir responsável|Em execução|Equipe indicada|Preparação","Registrar evidências|Em revisão|Checklist concluído|Execução","Revisar encerramento|Concluído|Aprovação do responsável|Revisão"], actions: ["Prévia de publicação"], related: ["campos","aprovacoes"]
        }),
        screen("aprovacoes", "Regras de aprovação", "Regra|Aplicação|Aprovador|Situação", "Nome da regra*|Evento*|Aprovador*|Condição@textarea|Vigência@date", {
          primary: "Nova regra", samples: ["Evidências completas|"+segment.job+"|Coordenação da filial|Ativo","Revisão do documento|Emissão|Responsável autorizado|Ativo"], actions: ["Testar regra de exemplo"], related: ["modelos"]
        }),
        screen("modelos", "Modelos de documentos", "Modelo|Versão|Responsável|Situação", "Nome do modelo*|Tipo*@select~Relatório~Certificado~Termo~Contrato|Cabeçalho|Texto do modelo@textarea|Revisão", {
          primary: "Novo modelo", samples: ["Relatório "+segment.short+"|v.3|Coordenação|Ativo","Termo de conclusão|v.2|Equipe técnica|Em revisão"], actions: ["Prévia do documento","Ver versão publicada"], related: ["historico-versoes"]
        }),
        screen("historico-versoes", "Versões publicadas", "Versão|Alteração|Autor|Data", "", {
          kind: "timeline", samples: ["v.3|Modelo de evidência revisado|Patrícia Melo|27/11/2026","v.2|Campo de responsável incluído|Patrícia Melo|21/11/2026"], related: ["modelos","etapas"]
        })
      ]),
      group("Estados do modo de campo", "device", [
        screen("campo-checklist", "Checklist de campo", "", "Ordem atribuída*|Conferir identificação@check|Registrar evidências@check|Validar conclusão@check|Observações@textarea", {
          kind: "form", primary: "Concluir demonstração do checklist", related: ["campo","campo-fotos","sincronizacao"]
        }),
        screen("campo-fotos", "Fotos e evidências de campo", "", "Descrição da evidência*|Arquivo de exemplo@file|Data da captura@date|Observações@textarea", {
          kind: "form", primary: "Prévia da evidência", related: ["campo-assinatura","campo","sincronizacao"]
        }),
        screen("campo-assinatura", "Assinatura de campo", "", "Nome do responsável*|Vínculo com a visita|Confirmação de ciência@check", {
          kind: "signature", primary: "Prévia da assinatura", related: ["campo-status","campo","sincronizacao"]
        }),
        screen("campo-status", "Atualização de status", "", "Ordem atribuída*|Novo status*@select~Em execução~Aguardando revisão~Concluído|Observação@textarea", {
          kind: "form", primary: "Prévia da alteração", related: ["campo","sincronizacao"]
        }),
        screen("sincronizacao", "Fila de sincronização", "Operação|Contexto|Horário|Situação", "", {
          kind: "integration", states: ["Pendente","Sincronizado","Conflito","Acesso revogado"],
          samples: ["Checklist da ordem|"+segment.short+" · Matriz BH|10:12|Pendente","Foto de evidência|"+segment.short+" · Matriz BH|10:14|Sincronizado","Alteração de status|"+segment.short+" · Matriz BH|10:18|Conflito","Atribuição alterada|"+segment.short+" · Contagem|10:20|Acesso revogado"],
          actions: ["Simular reconexão", "Visualizar conflito", "Visualizar revogação"], related: ["campo"]
        })
      ])
    ];
  }

  window.Tonni = { split, screen, group, segments, add, productAdministration, universal };
})();

