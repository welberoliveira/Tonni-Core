"use strict";

(() => {
  const U = window.TonniUI;
  const D = window.TonniDados;
  const {escape:e,route,link,button,title,panel,empty,badge,form,formValues} = U;
  const entryFields = [
    {id:"codigo",label:"Link ou código da reunião",type:"text",required:true,placeholder:"TONNI-OPS"},
    {id:"nome",label:"Nome de exibição",type:"text",required:true},
    {id:"senha",label:"Senha da sala",type:"password"},
    {id:"microfone",label:"Entrar com microfone ligado",type:"checkbox"},
    {id:"camera",label:"Entrar com câmera ligada",type:"checkbox"},
  ];
  const preferences = [
    {id:"microfone",label:"Microfone",type:"select",values:["Microfone simulado","Dispositivo indisponível"],required:true},
    {id:"camera",label:"Câmera",type:"select",values:["Câmera simulada","Dispositivo indisponível"],required:true},
    {id:"saida",label:"Alto-falante",type:"select",values:["Saída padrão","Fone simulado"],required:true},
    {id:"fundo",label:"Fundo virtual",type:"select",values:["Nenhum","Desfoque","Escritório"]},
    {id:"notificacoes",label:"Notificações sonoras",type:"checkbox"},
  ];
  const panels = {
    chat:[{id:"texto",label:"Mensagem",type:"text",required:true,maxLength:500}],
    quadro:[{id:"texto",label:"Nota do quadro",type:"text",required:true,maxLength:220}],
    salas:[
      {id:"quantidade",label:"Número de salas",type:"number",required:true,min:1,step:1},
      {id:"duracao",label:"Duração em minutos",type:"number",required:true,min:1,step:1},
      {id:"distribuicao",label:"Distribuição",type:"select",values:["Automática","Manual","Escolha do participante"],required:true},
      {id:"mensagem",label:"Mensagem de boas-vindas",type:"textarea"},
      {id:"retorno",label:"Permitir retorno à sala principal",type:"checkbox"},
      {id:"escolher",label:"Permitir escolha de sala",type:"checkbox"},
    ],
  };
  const defaults = {microfone:"Microfone simulado",camera:"Câmera simulada",saida:"Saída padrão",notificacoes:true};
  const knownPeople = ["Equipe Tonni","Gabriel Martins","Nina Costa"];

  function entry(state) {
    return title("Participar de uma reunião","Confira o código, seu nome e seus dispositivos antes de entrar.")+
      '<div class="tn-fill-split">'+panel(form("vc-entrar",entryFields,{codigo:state.query.get("codigo") || "",nome:state.session?.nome},
        {},"Participar"),"Dados da reunião")+panel('<div class="tn-preview"><div class="tn-person">VC</div><span>Prévia de mídia simulada</span></div>'+
        '<p class="tn-hint">Use TONNI-OPS para entrar na sala de exemplo.</p>',"Prévia")+'</div>';
  }

  function preferencePage(state) {
    return title("Preferências de áudio e vídeo","Selecione dispositivos e estados para a reunião de demonstração.")+
      panel(form("vc-preferencias",preferences,state.session?.preferencias || defaults,{},"Salvar preferências"),"Dispositivos");
  }

  function renderRoom(state) {
    const room = D.find(state.data,"reunioes",state.parts[1]);
    const meetingPage = link(route("reunioes"),"Voltar às reuniões","button secondary");
    if (!room) return title("Sala indisponível","",meetingPage)+panel(empty("Sala indisponível","Confira o código da reunião."));
    if (room.status==="Encerrada") return title(room.nome,"Reunião encerrada",meetingPage)+panel(empty("A reunião foi encerrada.","Você pode abrir outra reunião ou retornar ao catálogo."));
    const host = state.role==="Organizador";
    const listener = state.role==="Ouvinte";
    const joined = state.session?.sala===room.id;
    if (!host && !joined) return title("Entre pelo formulário da reunião","",meetingPage)+panel(empty(room.nome,"Confirme seu nome e a senha quando solicitada.",
      link(route("participar",new URLSearchParams({codigo:room.codigo})),"Abrir pré-entrada","button primary")));
    if (!host && room.aprovacao && !(room.admitidos || []).includes(state.session?.nome)) {
      return title(room.nome,"Sala de espera",meetingPage)+panel(empty("Aguardando aprovação","Atualize após a admissão no perfil Organizador.",
        button("vc-reload","Atualizar sala")));
    }
    const options = state.session?.midia || {};
    const roomName = state.query.get("painel") || "participantes";
    const query = key => new URLSearchParams({painel:key});
    const toggle = (id,on,off) => button("vc-"+id, options[id]?on:off);
    const links = [["participantes","Participantes"],["chat","Chat"],["quadro","Quadro branco"],["salas","Salas simultâneas"]].map(([key,label])=>
      link(route("sala/"+room.id,query(key)),label,"tn-tab"+(key===roomName?" active":""), key===roomName?'aria-current="page"':"")).join("");
    const names = [state.session?.nome || state.role,...knownPeople,...(room.admitidos || [])];
    const unique = [...new Set(names)];
    const dots = unique.map(name=>'<div class="tn-call-tile"><div class="tn-person">'+e(name.split(" ").slice(0,2).map(word=>word[0]).join(""))+
      '</div><strong>'+e(name)+'</strong><span>'+(name===names[0]?"Você · "+e(state.role):"Participante simulado")+'</span></div>').join("");
    const media = '<div class="tn-call-tools">'+(listener?"":toggle("microfone","Silenciar microfone","Ligar microfone")+
      toggle("camera","Desligar câmera","Ligar câmera")+toggle("tela","Parar compartilhamento","Compartilhar tela"))+
      toggle("mao","Abaixar mão","Levantar mão")+button("vc-layout", options.layout==="destaque"?"Vista em grade":"Vista de destaque")+
      button("vc-reacao","Enviar reação")+(host?button("vc-gravacao",room.gravando?"Parar gravação":"Gravar demonstração")+
      button("vc-encerrar","Encerrar reunião","button danger"):link(route("reunioes"),"Sair da sala","button secondary"))+'</div>';
    const labels = [
      room.gravando?"Gravação simulada em andamento":"",
      options.tela?"Compartilhamento simulado em andamento":"",
      options.mao?"Sua mão está levantada":"",
      (room.reacoes || []).length ? "Última reação: "+room.reacoes.at(-1).nome+" · "+room.reacoes.at(-1).texto : "",
    ].filter(Boolean);
    let context = "";
    if (roomName==="participantes") context = unique.map(name=>'<p class="tn-person-row">'+e(name)+'</p>').join("")+
      (host?'<h3>Na sala de espera</h3>'+((room.espera || []).map(name=>
        '<p class="tn-person-row">'+e(name)+'<button type="button" class="button secondary" data-action="vc-admitir" data-value="'+e(name)+'">Admitir</button></p>'
      ).join("") || '<p class="tn-hint">Nenhuma solicitação no momento.</p>'):"");
    if (roomName==="chat") context = (room.mensagens || []).map(item=>'<p class="tn-person-row"><strong>'+e(item.nome)+'</strong> '+e(item.texto)+'</p>').join("")+
      form("vc-chat",panels.chat,{},{},"Enviar");
    if (roomName==="quadro") context = (room.quadro || []).map(item=>'<p class="tn-board-note">'+e(item.texto)+'</p>').join("")+
      (listener?"":form("vc-quadro",panels.quadro,{},{},"Adicionar nota"));
    if (roomName==="salas") {
      context = (room.salas || []).map(sala=>'<p class="tn-person-row">'+e(sala.nome)+' · '+e(sala.duracao)+' min '+badge(sala.status)+
        (sala.status==="Aberta" && (host || sala.escolher || sala.distribuicao==="Escolha do participante") ?
          '<button type="button" class="button secondary" data-action="vc-entrar-sala" data-value="'+e(sala.nome)+'">'+(options.salaParalela===sala.nome?"Na sala":"Entrar")+'</button>':"")+'</p>').join("");
      if (options.salaParalela) {
        const active = room.salas.find(sala=>sala.nome===options.salaParalela);
        if (active?.status==="Aberta") context += '<p class="tn-hint">'+e(active.mensagem || active.nome)+'</p>'+
          (host || active.retorno ? button("vc-retornar-sala","Voltar à sala principal") : "");
      }
      context += host?form("vc-salas",panels.salas,{quantidade:2,duracao:10,distribuicao:"Automática",retorno:true},{},"Abrir salas")+
        (room.salas?.some(sala=>sala.status==="Aberta")?button("vc-fechar-salas","Fechar salas simultâneas"):""):
        '<p class="tn-hint">O organizador configura e abre as salas simultâneas.</p>';
    }
    const share = link(route("participar",new URLSearchParams({codigo:room.codigo})),"Link de entrada","button secondary");
    return title(room.nome,room.codigo+" · "+state.role,share)+
      '<div class="tn-call"><section class="tn-call-stage"><div class="tn-call-grid '+(options.layout==="destaque"?"tn-call-spotlight":"")+'">'+dots+'</div>'+
      (labels.length?'<p class="tn-call-state">'+labels.map(e).join(" · ")+'</p>':"")+media+'</section>'+
      panel('<nav class="tn-tabs" aria-label="Painéis da reunião">'+links+'</nav>'+context,"","tn-call-side")+'</div>';
  }

  function roomChange(state, services, work) {
    return services.mutate(data => {
      const room = D.get(data,"reunioes",state.parts[1]);
      if (room.status==="Encerrada") throw new Error("A reunião já foi encerrada.");
      work(room);
    });
  }

  async function submit(name, element, state, services) {
    const role = state.role;
    if (name==="vc-preferencias") {
      const values = formValues(element,preferences);
      services.session({preferencias:values});
      services.notify(Object.values(values).includes("Dispositivo indisponível")?"Preferências salvas. Um dispositivo está indisponível.":"Preferências salvas.");
      return;
    }
    if (name==="vc-entrar") {
      const values = formValues(element,entryFields);
      let code = values.codigo;
      if (code.includes("#/")) code = new URLSearchParams(code.split("?")[1]).get("codigo") || code;
      const room = (state.data.reunioes || []).find(item => item.codigo.toLowerCase()===code.toLowerCase());
      if (!room || room.status==="Encerrada") throw new Error("Sala indisponível. Confira o código da reunião.");
      if (role!=="Organizador" && room.protegida && room.senha!==values.senha) throw new Error("Senha incorreta. Confira a senha de demonstração.");
      const prefs = state.session?.preferencias || defaults;
      if (values.microfone && prefs.microfone==="Dispositivo indisponível" || values.camera && prefs.camera==="Dispositivo indisponível")
        throw new Error("Um dispositivo está indisponível. Desative-o ou selecione outro nas preferências.");
      if (room.aprovacao && role!=="Organizador") {
        await services.mutate(data => {
          const active = D.get(data,"reunioes",room.id);
          if (active.status==="Encerrada") throw new Error("A reunião já foi encerrada.");
          if (!active.admitidos.includes(values.nome) && !(active.espera ||= []).includes(values.nome)) active.espera.push(values.nome);
        });
      }
      services.session({role,sala:room.id,nome:values.nome,nomes:{...state.session?.nomes,[role]:values.nome},
        midia:{microfone:role!=="Ouvinte" && values.microfone,camera:role!=="Ouvinte" && values.camera}});
      services.go(route("sala/"+room.id));
      return;
    }
    const key = name.slice(3);
    if (key==="quadro" && role==="Ouvinte" || key==="salas" && role!=="Organizador") throw new Error("Ação indisponível para o perfil atual.");
    const values = formValues(element,panels[key]);
    await roomChange(state,services,room => {
      const person = state.session?.nome || role;
      if (key==="chat") room.mensagens.push({nome:person,texto:values.texto});
      if (key==="quadro") (room.quadro ||= []).push({nome:person,texto:values.texto});
      if (key==="salas") {
        if (values.quantidade>20) throw new Error("Informe de 1 a 20 salas para a demonstração.");
        room.salas = Array.from({length:values.quantidade},(_,index)=>({...values,nome:"Sala "+(index+1),status:"Aberta"}));
      }
    });
    services.notify(key==="salas"?"Salas simultâneas abertas.":"Conteúdo registrado.");
  }

  async function act(name, node, state, services) {
    const key = name.slice(3);
    if (key==="reload") { await services.refresh(); return; }
    if (["microfone","camera","tela","mao","layout","entrar-sala","retornar-sala"].includes(key)) {
      if (state.role==="Ouvinte" && ["microfone","camera","tela"].includes(key)) return;
      const media = {...state.session?.midia};
      if ((key==="microfone" || key==="camera") && !media[key] && state.session?.preferencias?.[key]==="Dispositivo indisponível")
        throw new Error("Dispositivo indisponível. Escolha outro nas preferências.");
      if (key==="layout") media.layout = media.layout==="destaque"?"grade":"destaque";
      else if (key==="entrar-sala") media.salaParalela = node.dataset.value;
      else if (key==="retornar-sala") delete media.salaParalela;
      else media[key] = !media[key];
      services.session({midia:media});
      services.render();
      return;
    }
    if (key!=="reacao" && state.role!=="Organizador") throw new Error("Ação disponível para o organizador.");
    await roomChange(state,services,room => {
      if (key==="encerrar") room.status = "Encerrada";
      if (key==="gravacao") room.gravando = !room.gravando;
      if (key==="reacao") room.reacoes.push({nome:state.session?.nome || state.role,texto:"Aplausos"});
      if (key==="fechar-salas") room.salas.forEach(sala=>sala.status="Encerrada");
      if (key==="admitir") {
        const user = node.dataset.value;
        room.espera = (room.espera || []).filter(name=>name!==user);
        if (!room.admitidos.includes(user)) room.admitidos.push(user);
      }
    });
    services.notify({encerrar:"Reunião encerrada.",admitir:"Participante admitido.",reacao:"Reação enviada.",
      "fechar-salas":"Salas encerradas.",gravacao:"Estado da gravação atualizado."}[key]);
  }

  window.TonniReunioes = {entry,preferencePage,renderRoom,submit,act};
})();
