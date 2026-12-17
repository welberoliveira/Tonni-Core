"use strict";

(() => {
  const { segments, universal, productAdministration, split } = window.Tonni;
  const { identities, dataset } = window.TonniIdentity;
  const order = ["extintores","sst","climatizacao","seguranca","dedetizacao","agua-e-gas","energia-solar","locacao"];
  const products = order.map(id => {
    const segment = segments.find(item => item.id === id);
    const identity = identities[id];
    return { ...segment, ...identity, color:identity.blue, tint:identity.pale, originalFixture:segment.fixture };
  });
  const app = document.querySelector("#tonni");
  const base = document.documentElement.dataset.base;
  const segment = products.find(product => product.id === document.documentElement.dataset.segmento);
  const publicSpace = {id:"catalogo",title:"Sistemas Tonni",groups:[],pages:[],defaultPage:""};
  const activeSegment = segment ? buildProduct(segment) : null;
  const activeSpace = activeSegment || publicSpace;

  const roleName = {administrador:"Administrador", tecnico:"Técnico"};
  const brl = new Intl.NumberFormat("pt-BR", {style:"currency",currency:"BRL",maximumFractionDigits:0});
  const sessionKey = activeSegment ? "tonni.demo.acesso."+activeSegment.id : "";
  const supportCache = new Map();
  const supportSelections = new WeakMap();
  const supportAttachmentLimit = 3 * 1024 * 1024;
  const previewImageTypes = new Set(["image/png","image/jpeg","image/gif","image/webp","image/avif","image/bmp"]);
  const supportTopics = {
    extintores:["Status da recarga na ordem de serviço","Na prévia da ordem, a recarga aparece como concluída antes da revisão da etiqueta.","Na captura, a etapa de recarga está concluída e a revisão da etiqueta ainda está pendente. Vamos conferir qual etapa determina a situação da ordem.","A equipe ainda não imprimiu a etiqueta. A diferença aparece ao voltar para a lista de ordens."],
    sst:["Filtros do relatório de exames ocupacionais","O filtro de unidade do relatório precisa manter a seleção ao trocar de período.","Reproduzimos a perda do filtro ao alterar o período. Vamos conferir se a mesma seleção é aplicada à exportação.","A planilha também volta para todas as unidades. A captura usa dados fictícios e mostra os filtros selecionados."],
    climatizacao:["Checklist de manutenção no PMOC","O checklist padrão da unidade não aparece ao abrir a manutenção de exemplo.","Vimos o plano na captura. Confirme se a ordem foi criada pelo calendário do PMOC ou diretamente pela lista de ordens.","Criamos pelo calendário do PMOC e vinculamos o plano antes de atribuir o técnico."],
    seguranca:["Foto do ponto de instalação","A foto do ponto fica na fila mesmo depois de simular a reconexão.","Localizamos o ponto na ordem. Vamos verificar a fila de fotos quando a conexão volta com a tela da ordem aberta.","O checklist e o status sincronizaram. Apenas a foto do ponto ficou na fila."],
    dedetizacao:["Prévia do certificado de atendimento","O endereço da área tratada não aparece no rodapé da prévia do certificado.","Vamos conferir se o modelo usa o endereço do local atendido registrado na ordem. A captura mostra onde o campo ficou em branco.","O endereço está preenchido no local atendido. O problema aparece depois de gerar a prévia do certificado."],
    "agua-e-gas":["Sequência das paradas na rota de entrega","A ordem das paradas da rota muda depois de atualizar a visualização.","Vamos comparar a ordem exibida na expedição com a rota aberta no celular. A captura mostra a sequência esperada.","A mudança ocorre ao recarregar a rota, depois de mover a segunda entrega para a primeira posição."],
    "energia-solar":["Geração estimada na proposta","A prévia da proposta arredonda a geração mensal de forma diferente da simulação.","Vimos a diferença na captura. Vamos comparar a precisão do dimensionamento com o valor que o modelo da proposta exibe.","A simulação ficou em 615,4 kWh por mês. A diferença só aparece na prévia da proposta."],
    locacao:["Disponibilidade após devolução de equipamento","O equipamento de exemplo ainda aparece reservado depois da conferência da devolução.","Vamos conferir a passagem da vistoria para a disponibilidade. A captura mostra que a devolução já foi registrada.","A vistoria foi concluída sem avarias. O item segue reservado quando abrimos o calendário de locação."]
  };
  let session = readSession();
  let role, company, branch, branchName, rolePerson;
  let returnTo = "";
  syncContext();

  function buildProduct(product) {
    const [workspace, ...shared] = universal(product);
    const groups = [workspace, ...product.groups, ...shared, ...productAdministration(product)];
    const pages = groups.flatMap(group=>group.pages);
    return {...product, groups, pages, defaultPage:"painel",
      companies:dataset(product.id,product.fixture)};
  }

  function readSession() {
    if (!sessionKey) return null;
    try {
      const value=JSON.parse(window.sessionStorage.getItem(sessionKey));
      if (value?.role==="administrador" || value?.role==="tecnico") return value;
    } catch {}
    return null;
  }

  function companiesAllowed() {
    return role==="tecnico" ? activeSegment.companies.slice(0,1) : activeSegment.companies;
  }

  function branchesAllowed(item = company) {
    return role==="tecnico" ? item.branches.filter(branch=>branch.id==="regional") : item.branches;
  }

  function syncContext() {
    if (!activeSegment) return;
    role=session?.role==="tecnico"?"tecnico":"administrador";
    const allowed=companiesAllowed();
    company=allowed.find(item=>item.id===session?.company)||allowed[0];
    const units=branchesAllowed(company);
    branch=units.find(item=>item.id===session?.branch)?.id||units[0].id;
    branchName=Object.fromEntries(company.branches.map(item=>[item.id,item.name]));
    rolePerson={administrador:company.admin,tecnico:company.person};
    activeSegment.fixture=company.fixture;
  }

  function setSession(value) {
    session=value;
    syncContext();
    try {
      if (session) window.sessionStorage.setItem(sessionKey,JSON.stringify(session));
      else window.sessionStorage.removeItem(sessionKey);
    } catch {}
  }

  function isAdminPage(page) {
    return page.adminOnly || ["parametros","campos","etapas","aprovacoes","modelos","historico-versoes","permissoes-clinicas"].includes(page.id);
  }

  function mayOpen(page) {
    return role==="administrador" || !isAdminPage(page);
  }

  const glyphs = {
    grid:"▦", trend:"↗", users:"♙", shield:"◇", settings:"⚙", lock:"⬡", building:"▥", link:"⌁",
    file:"▤", user:"○", flow:"⑂", device:"▣", fire:"♢", cross:"✚", wind:"≋", target:"⊙",
    drop:"◒", sun:"☼", box:"⬡", briefcase:"▣", money:"＄", calendar:"▧", wrench:"⌑",
    activity:"∿", truck:"▱", arrow:"→", plus:"+", back:"←", chevron:"⌄", search:"", bell:"◌",
    close:"×", menu:"☰", check:"✓", clock:"◷", download:"↓", more:"⋯", flag:"⚑",
    pin:"⌖", dots:"···", image:"▧", signature:"〰", offline:"◔", logout:"↪", refresh:"↻",
    circle:"●", route:"⌁", help:"?", globe:"◎", headset:""
  };
  const groupByPage = (space, id) => space.groups.find(group => group.pages.some(page => page.id === id));
  const getPage = (space, id) => space.pages.find(page => page.id === id);
  const escape = (value = "") => String(value).replace(/[&<>"']/g, char => ({
    "&":"&amp;", "<":"&lt;", ">":"&gt;", '"':"&quot;", "'":"&#39;"
  })[char]);
  const normalize = (value = "") => String(value).normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().trim();
  const icon = (name = "grid", extra = "") =>
    '<span aria-hidden="true" class="icon icon-'+escape(name)+' '+escape(extra)+'">'+escape(glyphs[name] ?? "·")+'</span>';
  const tag = (label, mode = tone(label)) => '<span class="tag '+escape(mode)+'"><i></i>'+escape(label)+'</span>';
  let current;
  let off = false;
  let scenario = 0;
  let openNav = false;
  let supportNotice = "";

  function tone(label) {
    const value = normalize(label);
    if (/rejeitad|bloquead|vencid|critica|conflito|frustrad|revogad|atrasad/.test(value)) return "danger";
    if (/concluid|finalizad|aprovad|aceito|fechado|disponivel|ativo|sincronizad|permitid|conferid|entregue|estavel|resolvid|confirmad/.test(value)) return "success";
    if (/atencao|alerta|revisao|pend|separar|vencer|em aberto|a receber|aguard|previsto/.test(value)) return "warning";
    if (/execucao|andamento|homologacao|em rota|programad|agendad|proposta|instalacao|triagem|em atendimento/.test(value)) return "info";
    return "neutral";
  }

  function locationRoute() {
    const hash = location.hash.startsWith("#/") ? location.hash.slice(2) : "";
    const [path = "", query = ""] = hash.split("?");
    const [id, variant, index] = path.split("/");
    const requested = getPage(activeSpace, id) || getPage(activeSpace, "painel");
    const next = {
      page:requested,
      variant:["novo","detalhe","editar"].includes(variant) ? variant : "",
      index:Number.isSafeInteger(Number(index)) ? Number(index) : 0,
      guide:new URLSearchParams(query).get("guia")
    };
    if (!session && requested.kind!=="auth") {
      if (id && id!=="selecao" && getPage(activeSpace,id)) returnTo="#/"+hash;
      return {...next,page:getPage(activeSpace,"login"),variant:""};
    }
    if (session && !session.ready && requested.kind!=="auth" && requested.id!=="selecao") {
      if (id && getPage(activeSpace,id)) returnTo="#/"+hash;
      return {...next,page:getPage(activeSpace,"selecao"),variant:""};
    }
    return next;
  }

  function href(id, options = {}) {
    const target = options.space || activeSpace;
    if (target.id==="catalogo") return base+"index.html";
    const sameProduct=target.id===activeSpace.id;
    const page=id || (sameProduct ? "painel" : "login");
    const prefix=sameProduct ? "" : base+target.id+"/index.html";
    const query=options.guide==null?"":"?guia="+encodeURIComponent(options.guide);
    return prefix+"#/"+page+(options.variant?"/"+options.variant:"")+query;
  }

  function navigate(target) {
    if (location.hash===target) render();
    else location.hash=target;
  }

  function startDemo(profile) {
    setSession({role:profile,ready:profile==="tecnico",clinical:false});
    off=false;
    if (profile==="administrador") navigate("#/selecao");
    else finishEntry();
  }

  function finishEntry() {
    const target=returnTo||"#/painel";
    returnTo="";
    navigate(target);
  }

  function switchUnit(id) {
    if (!branchesAllowed().some(unit=>unit.id===id)) return;
    setSession({...session,company:company.id,branch:id,ready:true});
    off=false;
    scenario=0;
    navigate("#/painel");
  }

  const variants = page => {
    const list = [];
    const tabular = page.columns.length > 0 && !["portal"].includes(page.kind);
    if (tabular) list.push(["detalhe/0","Detalhe"]);
    const hasEditor = ["list","board","calendar","timeline","document","integration","monitor","map"].includes(page.kind)
      || (page.kind === "report" && page.primary !== "Novo registro");
    if (page.fields.length > 0 && hasEditor) {
      list.push(["novo","Formulário"]);
      if (tabular) list.push(["editar/0","Edição"]);
    }
    return list;
  };

  function a(label, link, style = "button secondary", symbol = "", extra = "") {
    return '<a class="'+style+'" href="'+escape(link)+'" '+extra+'>'+ (symbol ? icon(symbol) : "") + escape(label)+'</a>';
  }

  function action(label, style = "button secondary", symbol = "", key = label) {
    return '<button class="'+style+'" type="button" data-demo="'+escape(key)+'">'+
      (symbol ? icon(symbol) : "")+escape(label)+'</button>';
  }

  function plainButton(label, attrs = "", style = "button secondary", symbol = "") {
    return '<button class="'+style+'" type="button" '+attrs+'>'+ (symbol ? icon(symbol) : "")+escape(label)+'</button>';
  }

  function mark() {
    return '<img class="official-mark" src="'+escape(base+'assets/marcas/tonni-tecnologia.png')+'" alt="" width="34" height="34">';
  }

  function spaceStyle(space) {
    return '--segment-color:'+space.blue+';--segment-tint:'+space.pale+';--segment-dark:'+space.dark+';--segment-orange:'+space.orange;
  }

  function spaceIcon(space, extra = "") {
    const src=base+"assets/marcas/"+space.id+"/simbolo.png";
    return '<span class="segment-icon '+extra+'" style="'+spaceStyle(space)+'"><img src="'+escape(src)+'" alt="" width="64" height="64"></span>';
  }

  function shell(content) {
    return '<div class="workspace'+(openNav ? ' nav-open' : '')+'">'+sidebar()+
      '<button data-nav-close class="mobile-backdrop" aria-label="Fechar menu"></button>'+
      '<div class="work-area">'+topbar()+
      '<main id="conteudo" tabindex="-1" class="main-content">'+content+'</main></div></div>'+
      '<dialog class="dialog" id="preview" aria-labelledby="dialog-title"></dialog>'+
      '<dialog class="dialog search-dialog" id="search-dialog" aria-labelledby="search-dialog-title"></dialog>'+
      '<dialog class="dialog support-dialog" id="support-dialog" aria-labelledby="support-title" aria-describedby="support-context"></dialog>'+
      '<div class="toast" id="toast" role="status" aria-live="polite"></div>';
  }

  function sidebarLink(label, target, symbol, selected, extra = "") {
    return '<a href="'+escape(target)+'" class="nav-link'+(selected ? " active" : "")+'"'+
      (selected ? ' aria-current="page"' : "")+'>'+icon(symbol)+'<span>'+escape(label)+'</span>'+extra+'</a>';
  }

  function sidebar() {
    const header='<a class="brand commercial-brand" href="'+escape(href("painel"))+'">'+spaceIcon(activeSegment)+
      '<span class="brand-name">tonni<span class="brand-dot">.</span><small>'+escape(activeSegment.label)+'</small></span></a>';
    const starter=[["painel","Visão geral","grid"],["fluxo","Fluxo guiado","flow"],["campo","Modo de campo","device"],["relatorios","Relatórios","trend"]];
    const pinned=new Set([...starter.map(([id])=>id),"login","recuperacao","mfa","convite","selecao","mapa","chamados"]);
    const navigation='<div class="nav-label">Operação</div>'+starter.map(([id,name,symbol])=>
      sidebarLink(name,href(id),symbol,current.page.id===id)).join("")+
      activeSpace.groups.slice(1).map(group=>{
        const pages=group.pages.filter(page=>!pinned.has(page.id)&&mayOpen(page));
        if(!pages.length)return "";
        const visible=pages.some(page=>page.id===current.page.id);
        return '<details class="nav-group" '+(visible?"open":"")+'><summary>'+icon(group.icon)+'<span>'+escape(group.title)+'</span>'+icon("chevron","nav-caret")+'</summary>'+
          '<div class="nav-child">'+pages.map(page=>'<a href="'+escape(href(page.id))+'"'+(page.id===current.page.id?' class="active" aria-current="page"':'')+'>'+escape(page.title)+'</a>').join("")+'</div></details>';
      }).join("");
    return '<aside class="sidebar" aria-label="Navegação principal"><div class="sidebar-brand">'+header+'</div>'+
      '<div class="workspace-chip"><span class="workspace-symbol">'+icon("building")+'</span><div><strong>'+escape(company.name)+'</strong><span>'+escape(branchName[branch])+'</span></div>'+
      '<a title="Selecionar empresa e filial" aria-label="Selecionar empresa e filial" href="'+escape(href("selecao"))+'">'+icon("chevron")+'</a></div>'+
      '<nav class="side-nav">'+navigation+'</nav><div class="sidebar-bottom">'+
      sidebarLink("Suporte Técnico",href("chamados"),"headset",current.page.id==="chamados")+
      sidebarLink("Mapa de telas",href("mapa"),"grid",current.page.id==="mapa")+
      '<div class="demo-marker"><i></i>Ambiente de demonstração</div></div></aside>';
  }

  function menuLink(label, link, symbol, selected = false) {
    return '<a class="dropdown-link'+(selected?" selected":"")+'" href="'+escape(link)+'">'+icon(symbol)+'<span>'+escape(label)+'</span>'+(selected?icon("check"):"")+'</a>';
  }

  function topbar() {
    const initials=rolePerson[role].split(" ").slice(0,2).map(part=>part[0]).join("");
    const units=branchesAllowed().map(unit=>'<button type="button" class="dropdown-link" data-switch-unit="'+unit.id+'">'+icon("building")+
      '<span>'+escape(unit.name)+'</span>'+(unit.id===branch?icon("check"):"")+'</button>').join("");
    return '<header class="topbar">'+plainButton("",'data-nav-toggle aria-label="Abrir menu"',"icon-button mobile-menu","menu")+
      '<div class="top-crumbs"><a href="'+escape(href("painel"))+'">'+escape(activeSpace.label)+'</a>'+icon("arrow","crumb-arrow")+
      '<span class="current-company">'+escape(company.name)+'</span></div>'+
      '<div class="top-actions">'+plainButton("Buscar telas",'data-open-search aria-label="Buscar telas"',"search-trigger","search").replace("</button>","<kbd>Ctrl K</kbd></button>")+
      plainButton("Suporte Técnico",'data-open-support aria-haspopup="dialog" aria-label="Suporte Técnico" title="Suporte Técnico"',"support-trigger","headset")+
      '<details class="dropdown branch-menu"><summary>'+icon("pin")+'<span>'+escape(branchName[branch])+'</span>'+icon("chevron")+'</summary><div class="dropdown-panel dropdown-right"><span class="dropdown-heading">Unidades autorizadas</span>'+
      units+'<div class="dropdown-rule"></div>'+menuLink("Selecionar empresa",href("selecao"),"building")+'</div></details>'+
      '<a class="icon-button notifications" href="'+escape(href("notificacoes"))+'" title="Notificações" aria-label="Notificações">'+icon("bell")+'<i></i></a>'+
      '<details class="dropdown profile-menu"><summary aria-label="Perfil e opções de conta"><span class="avatar">'+escape(initials)+'</span><span class="profile-copy"><strong>'+escape(rolePerson[role])+'</strong><small>'+roleName[role]+'</small></span>'+icon("chevron")+
      '</summary><div class="dropdown-panel dropdown-right"><span class="dropdown-heading">'+roleName[role]+'</span>'+
      menuLink("Meu perfil",href("perfil"),"user")+menuLink("Segurança da conta",href("seguranca-conta"),"lock")+
      (activeSegment.id==="sst"&&session.clinical?'<button type="button" class="dropdown-link" data-revoke-clinical>'+icon("shield")+'<span>Revogar acesso clínico de exemplo</span></button>':"")+
      '<div class="dropdown-rule"></div><button type="button" class="dropdown-link" data-sign-out>'+icon("logout")+'<span>Sair deste ambiente</span></button></div></details></div></header>';
  }

  function heading(title, note = "", tools = "", meta = "") {
    return '<div class="page-heading"><div>'+ (meta ? '<div class="eyebrow">'+meta+'</div>' : "")+
      '<h1>'+escape(title)+'</h1>'+(note?'<p>'+escape(note)+'</p>':"")+'</div>'+
      (tools?'<div class="heading-tools">'+tools+'</div>':"")+'</div>';
  }

  function metricGrid(items, icons = ["grid","clock","money","flag"]) {
    return '<div class="metric-grid" style="--metric-cols:'+Math.min(items.length,4)+'">'+items.map(([label,value,hint],i)=>
      '<article class="metric"><div class="metric-top"><span>'+escape(label)+'</span><span class="metric-icon metric-'+i+'">'+icon(icons[i%icons.length])+'</span></div><strong>'+escape(value)+'</strong>'+
      (hint?'<small>'+escape(hint)+'</small>':"")+'</article>'
    ).join("")+'</div>';
  }

  function home() {
    const tiles=products.map(product=>'<article class="product-card" style="'+spaceStyle(product)+'"><div class="product-card-mark">'+spaceIcon(product,"big")+'</div>'+
      '<div class="product-card-copy"><h2>'+escape(product.title)+'</h2><p>'+escape(product.description)+'</p></div>'+
      '<a class="product-link" href="'+escape(href("login",{space:product}))+'" aria-label="Acessar '+escape(product.title)+'">Acessar sistema '+icon("arrow")+'</a></article>').join("");
    const newProducts=(window.TonniNovosProdutos || []).map(product=>({
      ...product,blue:product.cor,pale:product.clara,dark:product.escura,orange:"#ff9650",
    }));
    const newTiles=newProducts.map(product=>'<article class="product-card" style="'+spaceStyle(product)+'">'+
      '<div class="product-card-mark">'+spaceIcon(product,"big")+'</div>'+
      '<div class="product-card-copy"><h2>'+escape(product.nome)+'</h2><p>'+escape(product.descricao)+'</p></div>'+
      '<a class="product-link" href="'+escape(base+product.id+'/index.html#/'+product.entrada)+'" aria-label="Acessar '+escape(product.nome)+'">Acessar sistema '+icon("arrow")+'</a></article>').join("");
    const featured=[...newProducts,...products].slice(0,8);
    const mosaic=[...featured.slice(0,4),null,...featured.slice(4)].map(product=>
      product?'<span class="mosaic-cell" style="'+spaceStyle(product)+'">'+spaceIcon(product)+'</span>':'<span class="mosaic-cell mosaic-central">'+mark()+'</span>').join("");
    return '<div class="public-shell"><header class="public-top"><a class="public-brand" href="'+escape(href(null,{space:publicSpace}))+'">'+mark()+
      '<span><b>tonni<span>.</span></b><small>tecnologia</small></span></a><a href="#sistemas" data-scroll-catalog class="public-nav">Sistemas '+icon("arrow")+'</a></header>'+
      '<main id="conteudo" tabindex="-1" class="public-main"><section class="public-hero"><div class="public-hero-copy"><h1>Sistemas de gestão <em>Tonni.</em></h1>'+
      '<p>Acesse o ambiente do seu segmento para gerenciar a operação da sua empresa.</p>'+
      '<a class="public-cta" href="#sistemas" data-scroll-catalog>Explorar sistemas '+icon("arrow")+'</a></div>'+
      '<div class="mosaic-field" aria-hidden="true"><div class="mosaic-board">'+mosaic+'</div></div></section>'+
      '<section class="product-section" id="sistemas" tabindex="-1"><div class="catalog-title"><h2>Escolha seu segmento</h2><span>'+(products.length+newProducts.length)+' sistemas</span></div>'+
      '<div class="product-grid">'+newTiles+tiles+'</div></section></main><footer class="public-footer"><span>Tonni Tecnologia</span><span>Ambientes de demonstração</span></footer></div>';
  }

  function dashboard() {
    const items=activeSegment.quick.map(id=>{
      const page=getPage(activeSpace,id);
      return '<a class="shortcut" href="'+escape(href(id))+'"><span class="shortcut-icon">'+icon(pageIcon(page))+'</span><strong>'+escape(page.title)+'</strong>'+icon("arrow")+'</a>';
    }).join("");
    const chosen=activeSegment.flow.slice(1,4).map(([id,label],i)=>'<li><a href="'+escape(guideHref(i+1))+'"><span class="step-pill">'+(i+2)+
      '</span><div><strong>'+escape(label)+'</strong><small>'+escape(getPage(activeSpace,id).title)+'</small></div>'+icon("arrow")+'</a></li>').join("");
    const {client,code,asset,person}=activeSegment.fixture;
    const liveCards=scopeMetrics();
    return heading("Visão geral",company.name+" · "+branchName[branch],
      a("Relatórios",href("relatorios"),"button secondary","trend")+a("Abrir fluxo guiado",href("fluxo"),"button primary","flow"),
      '<span>'+escape(activeSegment.label)+'</span>')+
      '<section class="product-dash-hero" style="'+spaceStyle(activeSegment)+'"><div class="product-dash-copy">'+spaceIcon(activeSegment,"big")+
      '<div><span class="hero-period">'+icon("calendar")+'Novembro de 2026</span><h2>'+escape(activeSegment.headline)+'</h2><p>'+escape(activeSegment.caption)+'</p></div></div>'+
      '<div class="product-dash-kpi"><span>'+escape(liveCards[0][0])+'</span><strong>'+escape(liveCards[0][1])+'</strong><canvas data-chart="hero" role="img" aria-label="Evolução demonstrativa da atividade"></canvas></div></section>'+
      metricGrid(liveCards)+
      '<div class="dashboard-grid"><section class="surface"><div class="surface-header"><div><h2>Acesso rápido</h2><p>Operação em '+escape(branchName[branch])+'</p></div></div><div class="shortcuts">'+items+'</div></section>'+
      '<section class="surface"><div class="surface-header"><div><h2>Caso em andamento</h2><p>'+escape(displayCase(code))+' · '+escape(client)+'</p></div>'+tag("Em execução","info")+'</div>'+
      '<div class="case-summary"><strong>'+escape(asset)+'</strong><span>'+escape(person)+'</span>'+a("Acompanhar caso",guideHref(0),"text-link","arrow")+'</div><ol class="guide-list compact">'+chosen+'</ol></section></div>';
  }

  function pageIcon(page) {
    return page.icon || ({
      report:"trend",calendar:"calendar",board:"grid",map:"route",document:"file",integration:"link",
      timeline:"clock",portal:"globe",matrix:"lock",calculator:"money",offline:"device",monitor:"activity",assistant:"search"
    })[page.kind] || (groupByPage(activeSpace,page.id)?.icon || "file");
  }

  function guideHref(index) {
    const id = activeSegment.flow[index]?.[0];
    return href(id,{guide:index});
  }

  function guide() {
    const segment = activeSegment;
    return heading("Fluxo guiado",segment.fixture.client+" · "+segment.fixture.place,
      a("Iniciar demonstração",guideHref(0),"button primary","arrow"))+
      '<section class="surface"><div class="surface-header"><div><h2>'+escape(segment.job)+'</h2><p>'+escape(displayCase(segment.fixture.code))+" · "+escape(segment.fixture.asset)+'</p></div>'+tag("Caso fictício","neutral")+'</div>'+
      '<ol class="guide-list">'+segment.flow.map(([id,label],i)=>'<li><a href="'+escape(guideHref(i))+'"><span class="step-pill">'+(i+1)+'</span><div><strong>'+escape(label)+'</strong><small>'+escape(getPage(activeSpace,id).title)+'</small></div>'+icon("arrow")+'</a></li>').join("")+'</ol></section>';
  }

  function guideBar() {
    if (!activeSegment || current.guide === null) return "";
    const i = Number(current.guide);
    const steps = activeSegment.flow;
    if (!Number.isInteger(i) || steps[i]?.[0] !== current.page.id) return "";
    return '<aside class="guide-bar"><div class="guide-indicator">'+icon("flow")+'</div><div><span>Etapa '+(i+1)+' de '+steps.length+'</span><strong>'+escape(steps[i][1])+'</strong></div><div class="guide-tools">'+
      (i ? a("Anterior",guideHref(i-1),"button secondary","back") : a("Ver etapas",href("fluxo"),"button secondary","flow"))+
      (i < steps.length-1 ? a("Próxima",guideHref(i+1),"button primary","arrow") : a("Rever fluxo",href("fluxo"),"button primary","check"))+'</div></aside>';
  }

  function allowedRelated(page) {
    return page.related.map(id => getPage(activeSpace,id)).filter(item=>item&&mayOpen(item));
  }

  function contextLinks(page) {
    const related = allowedRelated(page);
    if (!related.length) return "";
    return '<section class="surface related-panel"><div class="surface-header"><h2>Etapas relacionadas</h2></div><div class="related-list">'+
      related.map(item => a(item.title,href(item.id),"button secondary",pageIcon(item))).join("")+'</div></section>';
  }

  function displayCase(value) {
    const source=activeSegment.originalFixture;
    const target=activeSegment.fixture;
    const currentUnit=company.branches.find(item=>item.id===branch);
    let localized=String(value);
    const substitutions=[
      [source.client,target.client],[source.place,target.place],[source.code,target.code],
      [source.person,company.person],["Matriz BH",currentUnit.name],
      ["Unidade Contagem",currentUnit.name],[" · Contagem"," · "+currentUnit.city]
    ];
    for(const [before,after] of substitutions) {
      if(before && before!==after) localized=localized.replaceAll(before,after);
    }
    if (company.id==="empresa-b") {
      const alternateNames = [["Edifício Alameda","Condomínio Vale Novo"],["Mercado Estação","Mercado Colina"],
        ["Clínica Horizonte","Centro Médico Serra"],["Escola Travessia","Colégio Pôr do Sol"]];
      for (const [before,after] of alternateNames) {
        if (source.client!==before && target.client!==before) localized=localized.replaceAll(before,after);
      }
    }
    if (company.id==="empresa-b" || branch!=="matriz") {
      const contextMark=(company.id==="empresa-b"?"B":"A")+(branch==="regional"?"2":branch==="unidade"?"3":"1");
      localized=localized.replace(/\b([A-Z]{2,5}-\d{2,6})\b/g,(id)=>id+"-"+contextMark);
    }
    return localized;
  }

  function branchIndicators(unit, i) {
    const distribute=total=>{
      const first=Math.round(total*.55);
      const second=Math.round(total*.28);
      return [first,second,total-first-second];
    };
    const count=distribute(company.volume)[i];
    const revenue=distribute(company.revenue)[i];
    const pending=[Math.ceil(company.pending*.58),Math.floor(company.pending*.27),0];
    pending[2]=company.pending-pending[0]-pending[1];
    return [unit.name,String(count),company.serviceLevel-i+"%",brl.format(revenue),String(pending[i])];
  }

  function scopeMetrics(total=false) {
    const i=company.branches.findIndex(item=>item.id===branch);
    const [unit,count,rate,revenue,pending]=branchIndicators(company.branches[i],i);
    if(total) {
      return [["Registros no período",String(company.volume),company.name],["Dentro do prazo",company.serviceLevel+"%","Novembro de 2026"],
        ["Faturamento",brl.format(company.revenue),"Matriz e filiais"],["Pendências",String(company.pending),"Empresa selecionada"]];
    }
    return [[activeSegment.metrics[0][0],count,unit],["Dentro do prazo",rate,"Novembro de 2026"],
      ["Faturamento",revenue,"Na unidade selecionada"],["Pendências",pending,"Em acompanhamento"]];
  }

  function supportKey() {
    return ["tonni.demo.chamados",activeSegment.id,company.id,branch].join(".");
  }

  function supportState() {
    const key=supportKey();
    if (!supportCache.has(key)) {
      let records;
      try { records=JSON.parse(window.sessionStorage.getItem(key)); } catch {}
      supportCache.set(key,{
        tickets:Array.isArray(records)?records:records?.tickets||[],
        replies:records?.replies||{}
      });
    }
    return supportCache.get(key);
  }

  function supportTickets() {
    const [subject,description,reply,followUp]=supportTopics[activeSegment.id];
    const {tickets,replies}=supportState();
    return [
      {subject:"Ajuste de acesso à filial",category:"Acesso e permissões",priority:"Baixa",opened:"25/11/2026 · 14:10",updated:"25/11/2026 · 16:20",status:"Resolvido",author:company.admin,
        description:"O técnico está vinculado à filial "+branchName[branch]+", mas a unidade não aparece para ele na seleção de ambiente.",
        messages:[
          {author:"Suporte Tonni",side:"support",time:"25/11/2026 · 15:30",text:"Conferimos o vínculo da filial e atualizamos a permissão no ambiente de exemplo. Pode pedir ao técnico que entre novamente?"},
          {author:company.admin,time:"25/11/2026 · 16:20",text:"Confirmado. A filial já aparece na seleção e o técnico conseguiu acessar a unidade."}
        ]},
      {subject,category:"Funcionamento do sistema",priority:"Alta",opened:"27/11/2026 · 10:40",updated:"27/11/2026 · 14:35",status:"Em atendimento",description,author:company.person,
        attachments:[{name:"captura-"+activeSegment.id+".png",type:"image/png",sample:true}],
        messages:[
          {author:"Suporte Tonni",side:"support",time:"27/11/2026 · 12:20",text:reply},
          {author:company.person,time:"27/11/2026 · 14:35",text:followUp}
        ]},
      {subject:"Orientação sobre exportação de relatórios",category:"Dúvida de uso",priority:"Normal",opened:"28/11/2026 · 09:12",updated:"28/11/2026 · 09:15",status:"Aberto",author:company.admin,
        description:"A equipe da "+company.name+" gostaria de exportar os indicadores da unidade do mês anterior.",
        messages:[{author:"Suporte Tonni",side:"support",time:"28/11/2026 · 09:15",text:"Recebemos seu chamado. Vamos conferir quais formatos de exportação estão disponíveis para o perfil da sua filial."}]},
      ...tickets
    ].map((ticket,index)=>{
      const added=replies[supportProtocol(index)];
      if (!added?.length) return ticket;
      return {...ticket,opened:ticket.opened||ticket.updated,updated:added.at(-1).time,messages:[...(ticket.messages||[]),...added]};
    });
  }

  function supportProtocol(index) {
    return "SUP-"+String(1042+index).padStart(4,"0");
  }

  function attachmentSize(size) {
    return size>=1024*1024?new Intl.NumberFormat("pt-BR",{maximumFractionDigits:1}).format(size/(1024*1024))+" MB":Math.ceil(size/1024)+" KB";
  }

  function supportAttachment(file) {
    const samplePath=base+"assets/suporte/"+activeSegment.id+".png";
    const preview=previewImageTypes.has(file.type)?(file.sample?samplePath:"data:"+file.type+";base64,"+file.data):"";
    const attachmentAction=file.sample?
      a("Abrir imagem",samplePath,"button secondary","image",'target="_blank" rel="noopener" aria-label="Abrir '+escape(file.name)+' em outra aba"'):
      a("Baixar","data:application/octet-stream;base64,"+file.data,"button secondary","download",'download="'+escape(file.name)+'" aria-label="Baixar '+escape(file.name)+'"');
    return '<li class="support-attachment">'+(preview?'<img loading="lazy" src="'+escape(preview)+'" alt="Prévia de '+escape(file.name)+'">':'<span class="support-file-icon">'+icon("file")+'</span>')+
      '<span class="support-file-info"><strong>'+escape(file.name)+'</strong><small>'+(file.sample?"Imagem de exemplo":attachmentSize(file.size))+'</small></span>'+
      attachmentAction+'</li>';
  }

  function supportConversation(ticket) {
    const messages=[{author:ticket.author||"Solicitante",time:ticket.opened||ticket.updated,text:ticket.description,attachments:ticket.attachments},...(ticket.messages||[])];
    return '<section class="support-conversation" aria-labelledby="support-history"><h3 id="support-history">Histórico de mensagens</h3><ol class="support-thread">'+messages.map(message=>{
      const fromSupport=message.side==="support";
      const files=message.attachments||[];
      return '<li class="support-message'+(fromSupport?' support-reply':'')+'" tabindex="-1"><span class="support-message-mark">'+icon(fromSupport?"headset":"user")+'</span>'+
        '<div class="support-message-body"><header><div><strong>'+escape(message.author)+'</strong><span>'+ (fromSupport?"Resposta do suporte":"Solicitante")+'</span></div><small>'+escape(message.time)+'</small></header>'+
        '<p class="support-description">'+escape(message.text)+'</p>'+(files.length?'<div class="support-message-files"><h4>Anexos</h4><ul>'+files.map(supportAttachment).join("")+'</ul></div>':"")+'</div></li>';
    }).join("")+'</ol>'+(!messages.some(message=>message.side==="support")?'<p class="support-waiting">Aguardando a primeira resposta do suporte.</p>':"")+'</section>'+
      '<section class="support-composer" aria-labelledby="support-reply-title"><h3 id="support-reply-title">Responder ao chamado</h3>'+
      '<form data-form="support-reply"><div class="form-field"><label for="support-reply-body">Mensagem</label><textarea id="support-reply-body" name="descricao" required maxlength="1200" rows="3" placeholder="Escreva sua resposta"></textarea></div>'+
      supportPicker("support-reply-files")+'<div class="support-composer-actions"><button class="button primary" type="submit">'+icon("arrow")+'Enviar resposta</button></div></form></section>';
  }

  function adminRows(page) {
    const unit=company.branches.find(item=>item.id===branch);
    switch(page.id) {
      case "empresas":
        return company.branches.map((item,i)=>[item.name,i?"Filial":"Matriz",item.city,i?company.person:company.admin,"Ativo"]);
      case "consolidado":
        return company.branches.map((item,i)=>branchIndicators(item,i));
      case "usuarios":
        return [[company.admin,"Administrador","Todas as unidades da empresa","Ativo"],[company.person,"Técnico",company.branches[1].name,"Ativo"],["Daniela Faria","Técnico",company.branches[2].name,"Pendente"]];
      case "auditoria": {
        const events=[
          ["Consulta a documento",company.person,unit.name,"28/11/2026 08:35","Permitido"],
          ["Mudança de permissão",company.admin,unit.name,"28/11/2026 09:09","Permitido"],
          ["Exportação de relatório",company.admin,unit.name,"28/11/2026 10:04","Permitido"]
        ];
        if(activeSegment.id==="sst")events.push(["Consulta a prontuário",company.admin,unit.name,"28/11/2026 10:21","Bloqueado"]);
        return events;
      }
      case "integracoes": {
        const rows=[["Identidade e convites",company.name,"28/11/2026 08:00","Configurado"],["Relatórios e arquivos",unit.name,"28/11/2026 09:30","Configurado"]];
        const links={sst:"eSocial",extintores:"Fiscal de serviços",climatizacao:"Sensores de temperatura","agua-e-gas":"Mapas e roteamento","energia-solar":"Fonte de irradiância"};
        if(links[activeSegment.id])rows.push([links[activeSegment.id],unit.name,"27/11/2026 16:20","Homologação"]);
        return rows;
      }
      case "exportacoes":
        return [["Desempenho de novembro","CSV",unit.name,"Concluído"],["Indicadores da empresa","PDF",company.name,"Concluído"]];
      case "relatorios":
        return scopeMetrics().map(([label,value])=>[label,unit.name,"Novembro de 2026",value]);
      default:
        return null;
    }
  }

  function dataRows(page) {
    if (page.id==="chamados") {
      return supportTickets().map(({subject,category,priority,updated,status},index)=>[supportProtocol(index),subject,category,priority,updated,status]);
    }
    const scoped=adminRows(page);
    if (scoped) return scoped;
    let rows;
    if (page.samples.length) {
      rows=page.samples.map(sample => (Array.isArray(sample)?sample:split(sample)).map(displayCase));
    } else if (page.columns.length) {
      const primary=activeSegment.fixture;
      const items=[primary,
        {client:"Centro Comercial Primavera",place:"Recepção · unidade 02",asset:"Equipamento em avaliação",code:"DEMO-026",person:"Daniela Faria"},
        {client:"Unidade Viver Bem",place:"Setor operacional",asset:"Item em revisão",code:"DEMO-029",person:"Aline Mendes"}];
      rows=items.map((entry,i)=>page.columns.map((label,j)=>displayCase(exampleCell(label,j,i,page,entry))));
    } else {
      rows=[];
    }
    if (role==="tecnico"&&["ordens","quadro"].includes(page.id) && rows.length) {
      const owner=page.columns.findIndex(label=>/responsável|técnico/i.test(label));
      const assigned=owner<0?rows.slice(0,1):rows.filter(row=>row[owner]===company.person);
      if (assigned.length) return assigned.slice(0,1);
      const first=rows[0].slice();
      if(owner>=0)first[owner]=company.person;
      return [first];
    }
    return rows;
  }

  function exampleCell(col, index, row, page, f) {
    const key = normalize(col);
    if (/situacao|^status$/.test(key)) return page.states[row%page.states.length];
    if (/cliente|empregador|fornecedor/.test(key)) return f.client;
    if (/local|endereco|unidade|area/.test(key)) return f.place;
    if (/equipe|tecnic|responsavel|profissional|autor|entregador/.test(key)) return f.person;
    if (/equipamento|material|item|produto/.test(key)) return f.asset;
    if (/data|entrada|prazo|validade|inicio|^fim$|entrega prevista/.test(key)) return ["27/11/2026","30/11/2026","02/12/2026"][row];
    if (/valor|total|custo|saldo/.test(key)) return ["R$ 420,00","R$ 285,00","R$ 168,00"][row];
    if (/quantidade|pessoas|pontos|paradas|itens/.test(key)) return ["2","4","1"][row];
    if (/versao|revisao/.test(key)) return ["v.3","v.2","v.1"][row];
    if (/horario|hora|janela/.test(key)) return ["09:30","11:15","14:10"][row];
    if (/ambiente/.test(key) && page.kind === "integration") return "Homologação";
    if (index === 0) return (/codigo|ordem|protocolo|evento|lote|registro|documento/.test(key) ? f.code : col+" de exemplo "+(row+1));
    return ["Referência vinculada","Próxima revisão","Caso de exemplo"][row];
  }

  function visibleRows(page) {
    const rows=dataRows(page).map((cells,index)=>({cells,index}));
    return page.id==="chamados"?rows.reverse():rows;
  }

  function toolbar(page, showDates = false) {
    const statuses = new Set(page.states);
    if (page.columns.some(col => /situação|status/i.test(col))) {
      dataRows(page).forEach(row => { if (row.at(-1)) statuses.add(row.at(-1)); });
    }
    const date = showDates?'<label class="toolbar-choice">'+icon("calendar")+'<select aria-label="Período de demonstração" data-period><option>Novembro de 2026</option><option>Outubro de 2026</option><option>Dezembro de 2026</option></select></label>':"";
    return '<div class="toolbar"><label class="table-search">'+icon("search")+'<input type="search" data-table-query placeholder="Buscar nesta tela" aria-label="Buscar nesta tela"></label>'+
      '<div class="toolbar-right">'+date+
      (page.columns.some(col => /situação|status/i.test(col))?'<label class="toolbar-choice">'+icon("flag")+'<select data-table-status aria-label="Situação"><option value="">Todas as situações</option>'+Array.from(statuses).map(label=>'<option>'+escape(label)+'</option>').join("")+'</select></label>':"")+
      '</div></div>';
  }

  function table(page, options = {}) {
    if (!page.columns.length) return "";
    const list = visibleRows(page);
    const body = list.map(({cells,index})=>{
      const status = page.columns.some(col => /situação|status/i.test(col)) ? cells.at(-1) : "";
      return '<tr data-record data-status="'+escape(status)+'"><th scope="row"><a href="'+escape(href(page.id,{variant:"detalhe/"+index,guide:current.guide}))+'">'+escape(cells[0]||"Registro de exemplo")+'</a></th>'+
      page.columns.slice(1).map((col,j)=>{
        const value = cells[j+1] || "—";
        return '<td>'+(/situação|status/i.test(col)?tag(value):escape(value))+'</td>';
      }).join("")+
      '<td class="open-record"><a title="Abrir detalhe" aria-label="Abrir detalhe de '+escape(cells[0])+'" href="'+escape(href(page.id,{variant:"detalhe/"+index,guide:current.guide}))+'">'+icon("arrow")+'</a></td></tr>';
    }).join("");
    return '<section class="surface table-surface" data-filter-area>'+
      (options.title?'<div class="surface-header"><h2>'+escape(options.title)+'</h2></div>':"")+
      (options.toolbar===false?"":toolbar(page,options.dates))+
      '<div class="table-scroll"><table><thead><tr>'+page.columns.map(label=>'<th scope="col">'+escape(label)+'</th>').join("")+'<th scope="col"><span class="sr-only">Ações</span></th></tr></thead><tbody>'+body+'</tbody></table></div>'+
      '<div class="table-empty" hidden data-empty>'+icon("search")+'<strong>Nenhum registro de exemplo neste recorte</strong></div>'+
      '<div class="table-footer"><span data-filter-count>'+list.length+' '+(list.length===1?"registro":"registros")+'</span><span>'+escape(branchName[branch])+' · Dados de exemplo</span></div></section>';
  }

  function formField(field, i, values = []) {
    const label = escape(field.label);
    const value = values[i] ?? "";
    const name = "campo-"+i;
    const mark = field.required ? '<span class="required" aria-hidden="true">*</span>' : "";
    const attr = ' id="'+name+'" name="'+escape(field.label)+'"'+(field.required?' aria-required="true"':"");
    if (field.type === "check") {
      return '<label class="check-field" for="'+name+'"><input type="checkbox"'+attr+(value===true?" checked":"")+'><span>'+label+mark+'</span></label>';
    }
    let control;
    if (field.type === "select") {
      control = '<select'+attr+'><option value="">Selecione</option>'+field.choices.map(choice=>'<option'+(choice===value?" selected":"")+'>'+escape(choice)+'</option>').join("")+'</select>';
    } else if (field.type === "textarea") {
      control = '<textarea'+attr+' rows="3" placeholder="Digite uma referência de exemplo">'+escape(value)+'</textarea>';
    } else if (field.type === "file") {
      control = '<label class="file-field" for="'+name+'">'+icon("image")+'<span>Selecionar arquivo de exemplo</span><input type="file"'+attr+'></label>';
    } else {
      const placeholders = {email:"exemplo@tonni.test",tel:"(00) 00000-0000",password:"Senha de demonstração",number:"0",text:""};
      const val = field.type === "color" ? value || activeSegment?.color || "#16706d" : value;
      const safeType = ["text","number","date","time","datetime-local","tel","email","password","color"].includes(field.type) ? field.type : "text";
      control = '<input type="'+safeType+'"'+attr+' value="'+escape(val)+'"'+
        (placeholders[safeType] !== undefined?' placeholder="'+placeholders[safeType]+'"':"")+
        (safeType==="number"?' step="any"':"")+(safeType==="password"?' autocomplete="new-password"':"")+'>';
    }
    return '<div class="form-field'+(["textarea","file"].includes(field.type)?" wide":"")+'"><label for="'+name+'">'+label+mark+'</label>'+control+'</div>';
  }

  function form(page, options = {}) {
    const title = options.title || "Dados do registro";
    const submit = options.submit || page.primary;
    const values = options.values || page.values || [];
    const footer = options.cancel ? a("Voltar",options.cancel,"button secondary","back") : "";
    return '<section class="surface form-surface"><div class="surface-header"><h2>'+escape(title)+'</h2></div>'+
      '<form novalidate data-form="'+escape(options.mode||"preview")+'" data-label="'+escape(submit)+'"><div class="form-grid">'+
      page.fields.map((field,i)=>formField(field,i,values)).join("")+(options.extra||"")+
      '</div><div class="form-footer">'+footer+'<button type="submit" class="button primary">'+escape(submit)+icon("arrow")+'</button></div></form></section>';
  }

  function pageActions(page) {
    if (page.id==="chamados") return plainButton(page.primary,'data-open-support aria-haspopup="dialog"',"button primary","plus");
    const buttons = visibleActions(page).map(label=>action(label));
    const assignedOnly=role==="tecnico"&&["ordens","quadro"].includes(page.id);
    if (!assignedOnly && (page.primary !== "Novo registro" || (page.fields.length && page.kind !== "report"))) {
      if (variants(page).some(([route])=>route==="novo")) {
        buttons.push(a(page.primary,href(page.id,{variant:"novo",guide:current.guide}),"button primary","plus"));
      } else if (!["form","signature","calculator","context"].includes(page.kind)) {
        buttons.push(action(page.primary,"button primary","plus"));
      }
    }
    return buttons.length?'<div class="page-toolbar-actions">'+buttons.join("")+'</div>':"";
  }

  function standardHeader(page) {
    const group = groupByPage(activeSpace,page.id);
    return heading(page.title,page.note || "",pageActions(page),
      group?'<a href="'+escape(href(activeSpace.defaultPage))+'">'+escape(group.title)+'</a>'+icon("chevron","eyebrow-chevron")+'<span>'+escape(branchName[branch])+'</span>':"");
  }


  function report(page) {
    const consolidated=page.id==="consolidado";
    const items = consolidated ? scopeMetrics(true) : page.id==="relatorios" ? scopeMetrics() : page.metrics||scopeMetrics();
    const filters = '<div class="report-filters surface"><div><label for="report-from">Período inicial</label><input type="date" id="report-from" value="2026-11-01"></div>'+
      '<div><label for="report-to">Período final</label><input type="date" id="report-to" value="2026-11-30"></div>'+
      '<div><label for="report-branch">'+(consolidated?"Filiais da empresa":"Filial atual")+'</label><select id="report-branch" '+(consolidated?"data-report-unit":"disabled")+'>'+
      (consolidated?'<option value="">Todas autorizadas</option>':"")+
      (consolidated?branchesAllowed():branchesAllowed().filter(item=>item.id===branch)).map(unit=>'<option>'+escape(unit.name)+'</option>').join("")+'</select></div>'+
      action("Prévia dos filtros","button primary","trend")+'</div>';
    const specific = page.fields.length && page.primary === "Novo registro" ?
      '<details class="report-specific"><summary>Filtros do módulo '+icon("chevron")+'</summary>'+form(page,{title:"Recorte de demonstração",submit:"Ver prévia do recorte"})+'</details>' : "";
    return filters+specific+metricGrid(items)+'<section class="surface report-chart"><div class="surface-header"><div><h2>Indicadores do período</h2><p>'+
      escape(company.name)+' · Novembro de 2026</p></div>'+tag(activeSegment.short,"neutral")+'</div>'+
      '<div class="report-canvas"><canvas data-chart="report" role="img" aria-label="Evolução ilustrativa ao longo do mês"></canvas></div><div class="report-axis"><span>01 nov</span><span>06 nov</span><span>12 nov</span><span>18 nov</span><span>24 nov</span><span>30 nov</span></div></section>'+
      table(page,{title:"Dados de referência",dates:true});
  }

  function board(page) {
    const rows = visibleRows(page);
    const groups = Array.from(new Set([...page.states,...rows.map(({cells})=>cells.at(-1)).filter(Boolean)]));
    return '<section class="surface board-shell"><div class="surface-header"><h2>Quadro de etapas</h2>'+tag("Dados de exemplo","neutral")+'</div>'+
      '<div class="board-scroll"><div class="kanban" style="--board-cols:'+Math.min(groups.length,5)+'">'+groups.map(label => {
        const matches = rows.filter(({cells})=>cells.at(-1)===label);
        return '<section class="kanban-column"><div class="column-heading">'+tag(label)+'<span>'+matches.length+'</span></div>'+
          (matches.length?matches.map(({cells,index})=>'<a class="kanban-card" href="'+escape(href(page.id,{variant:"detalhe/"+index,guide:current.guide}))+'"><strong>'+escape(cells[0])+'</strong><span>'+escape(cells[1]||"Caso de exemplo")+'</span><small>'+escape(cells[2]||"")+'</small></a>').join(""):'<p class="kanban-empty">Nenhum registro</p>')+'</section>';
      }).join("")+'</div></div></section>'+table(page,{title:"Registros do quadro"});
  }

  function calendar(page) {
    const week = ["Seg · 23","Ter · 24","Qua · 25","Qui · 26","Sex · 27"];
    const rows = visibleRows(page);
    const cells = [];
    for (const hour of ["08:00","10:00","13:00","15:00"]) {
      cells.push('<div class="calendar-time">'+hour+'</div>');
      for (let day=0;day<5;day++) {
        const recordIndex = (day+hour.length)%Math.max(rows.length,1);
        const entry = rows[recordIndex];
        const show = Boolean(entry) && (day+Number(hour.slice(0,2)))%3===0;
        cells.push('<div class="calendar-cell">'+(show?'<a href="'+escape(href(page.id,{variant:"detalhe/"+entry.index,guide:current.guide}))+'" class="calendar-event"><strong>'+escape(entry.cells[0])+'</strong><small>'+escape(entry.cells[1]||"Atividade de exemplo")+'</small></a>':"")+'</div>');
      }
    }
    return '<section class="surface calendar-shell"><div class="surface-header"><div><h2>Calendário</h2><p>23 a 27 de novembro de 2026</p></div>'+
      action("Revisar disponibilidade","button secondary","calendar")+'</div><div class="calendar-scroll"><div class="calendar-grid"><div></div>'+
      week.map(day=>'<div class="calendar-day">'+day+'</div>').join("")+cells.join("")+'</div></div></section>'+
      table(page,{title:"Compromissos de exemplo",dates:true});
  }

  function documentPage(page) {
    const [title, line, ...notes] = (page.document || [page.title, activeSegment.fixture.client, "Documento de exemplo"]).map(displayCase);
    return '<div class="document-layout"><section class="surface document-view"><div class="surface-header"><h2>Prévia do documento</h2>'+tag("Amostra","neutral")+'</div>'+
      '<article class="document-paper"><div class="document-brand">'+mark()+'<strong>Tonni</strong><span>'+escape(activeSegment?.short||"Matriz")+'</span></div>'+
      '<div class="document-body"><small>27 de novembro de 2026</small><h2>'+escape(title)+'</h2><strong>'+escape(line)+'</strong>'+
      notes.map(note=>'<p>'+escape(note)+'</p>').join("")+
      '<dl class="document-meta"><div><dt>Filial</dt><dd>'+escape(branchName[branch])+'</dd></div><div><dt>Identificação</dt><dd>'+escape(displayCase(activeSegment.fixture.code))+'</dd></div></dl>'+
      '<div class="document-signature"><span></span><small>Responsável de exemplo</small></div></div></article></section>'+
      '<div>'+table(page,{title:"Documentos de referência",toolbar:false})+
      '<section class="surface document-controls"><div class="surface-header"><h2>Prévia e evidências</h2></div><div class="stack-controls">'+
      action("Prévia de impressão","button secondary","file")+action("Prévia de assinatura","button secondary","signature")+
      (allowedRelated(page)[0]?a(allowedRelated(page)[0].title,href(allowedRelated(page)[0].id),"button secondary","arrow"):"")+
      '</div></section></div></div>';
  }

  function timeline(page) {
    const items = visibleRows(page);
    return '<section class="surface timeline-shell"><div class="surface-header"><h2>Linha do tempo</h2>'+tag("Caso de exemplo","neutral")+'</div>'+
      '<ol class="timeline">'+items.map(({cells,index})=>'<li><span class="timeline-point"></span><a href="'+escape(href(page.id,{variant:"detalhe/"+index,guide:current.guide}))+'"><strong>'+escape(cells[0])+'</strong><p>'+escape(cells.slice(1,3).join(" · "))+'</p></a></li>').join("")+
      '</ol></section>'+table(page,{title:"Registros do histórico"});
  }

  function integration(page) {
    const checks = page.id === "sincronizacao"
      ? [["Fila local","4 operações fictícias"],["Acesso","Revalidação na reconexão"],["Revisão","Um conflito ilustrado"]]
      : [["Ambiente","Demonstração"],["Retornos","Exemplos de aceite e falha"],["Credenciais","Referência fictícia"]];
    return '<section class="surface process-overview">'+checks.map(([title,note],i)=>'<div><span class="process-icon">'+icon(["link","shield","clock"][i])+'</span><strong>'+title+'</strong><p>'+note+'</p></div>').join("")+
      '</section>'+table(page,{title:page.id==="sincronizacao"?"Operações de campo":"Registros do conector",dates:true});
  }

  function routeMap(page) {
    const items = visibleRows(page);
    const dots = [[16,72],[43,45],[62,62],[82,26],[90,42]];
    return '<div class="route-layout"><section class="surface"><div class="surface-header"><div><h2>Roteiro de exemplo</h2><p>Mapa esquemático</p></div>'+tag("Rota demonstrativa","neutral")+'</div>'+
      '<div class="map-board"><canvas data-chart="map" aria-label="Mapa esquemático com paradas numeradas" role="img"></canvas>'+
      dots.slice(0,items.length).map(([x,y],i)=>'<a class="map-dot" aria-label="Abrir parada '+(i+1)+'" href="'+escape(href(page.id,{variant:"detalhe/"+items[i].index,guide:current.guide}))+'" style="--map-x:'+x+'%;--map-y:'+y+'%">'+(i+1)+'</a>').join("")+
      '</div></section><section class="surface"><div class="surface-header"><h2>Paradas</h2></div><ol class="guide-list compact">'+items.map(({cells,index},i)=>
      '<li><a href="'+escape(href(page.id,{variant:"detalhe/"+index,guide:current.guide}))+'"><span class="step-pill">'+(i+1)+'</span><div><strong>'+escape(cells[1]||cells[0])+'</strong><small>'+escape(cells.slice(2).join(" · "))+'</small></div>'+icon("arrow")+'</a></li>').join("")+'</ol></section></div>'+
      table(page,{title:"Detalhe das paradas"});
  }

  function calculator(page) {
    const currentExample = page.scenarios[scenario] || page.scenarios[0];
    return '<div class="calculator-layout">'+form(page,{title:"Entradas de referência",submit:"Ver prévia das entradas"})+
      '<section class="surface calculator-result"><div class="surface-header"><div><h2>Resultados demonstrativos</h2><p>Valores fixos do cenário selecionado.</p></div></div>'+
      '<div class="tabs scenario-tabs" role="group" aria-label="Cenários">'+page.scenarios.map((item,i)=>plainButton(item.name,'data-scenario="'+i+'" aria-pressed="'+(scenario===i)+'"',"tab"+(scenario===i?" selected":""))).join("")+
      '</div><div class="calculator-metrics">'+currentExample.metrics.map(([label,value])=>'<div><span>'+escape(label)+'</span><strong>'+escape(value)+'</strong></div>').join("")+
      '</div></section></div>';
  }

  function monitor(page) {
    const charts = page.id === "projeto-tecnico"
      ? '<div class="panel-array" aria-label="Arranjo ilustrativo de 16 módulos fotovoltaicos">'+Array.from({length:16},(_,i)=>'<div title="Módulo '+(i+1)+'"></div>').join("")+'</div>'
      : '<div class="report-canvas"><canvas data-chart="monitor" role="img" aria-label="Leituras ilustrativas de temperatura"></canvas></div>';
    return metricGrid(page.metrics||activeSegment.metrics)+'<section class="surface report-chart"><div class="surface-header"><div><h2>'+escape(page.id==="projeto-tecnico"?"Arranjo de exemplo":"Histórico da leitura")+'</h2><p>Visualização demonstrativa</p></div>'+tag("Amostra","neutral")+'</div>'+charts+'</section>'+
      table(page,{title:"Registros de referência"});
  }

  function portal(page) {
    return '<section class="surface portal-header"><div>'+spaceIcon(activeSegment,"big")+'<div><h2>'+escape(page.title)+'</h2><p>'+escape(activeSegment.title)+' · '+escape(branchName[branch])+'</p></div></div>'+tag("Visão do cliente","neutral")+'</section>'+
      '<div class="public-grid">'+dataRows(page).map((cells,i)=>'<article class="surface catalog-item"><span class="catalog-graphics c-'+i+'">'+icon(page.id==="portaldocliente"?"file":activeSegment.icon)+'</span><h3>'+escape(cells[0])+'</h3><p>'+escape(cells[1]||"")+'</p>'+
      '<strong>'+escape(cells[2]||"")+'</strong>'+action(page.primary,"button secondary","arrow",page.primary+" · "+cells[0])+'</article>').join("")+'</div>'+
      (page.fields.length?form(page,{title:"Prévia da experiência do cliente"}):"");
  }

  function assistantPage(page) {
    const special = page.id === "importacao";
    return '<section class="surface assistant-panel"><div class="surface-header"><div><h2>'+escape(special?"Entrada e revisão de dados":"Perguntas de exemplo")+'</h2><p>'+escape(special?"Confira campos e vínculos antes da importação.":"Consulte referências fictícias de validades e cobrança.")+'</p></div></div>'+
      '<div class="prompts">'+dataRows(page).map(cells=>action(cells[0],"button secondary","search","Ver exemplo · "+cells[0])).join("")+'</div></section>'+
      (page.fields.length?form(page,{title:"Área de demonstração"}):"")+table(page);
  }

  function permissions(page) {
    const scales = ["Consultar","Criar","Alterar","Aprovar","Exportar"];
    const groups = page.rows.map((label,i)=>'<tr><th scope="row">'+escape(label)+'</th>'+scales.map((scale,k)=>{
      const locked = label==="Autorização clínica";
      const enabled = i<3 && k<3 && !(i===2&&k>0);
      return '<td><input aria-label="'+escape(label+" · "+scale)+'" type="checkbox"'+(enabled?" checked":"")+(locked?" disabled":"")+'></td>';
    }).join("")+'</tr>').join("");
    const fields = page.fields.map(field=>field.label==="Unidade"?{...field,choices:company.branches.map(unit=>unit.name)}:field);
    const note=activeSegment.id==="sst"?"O prontuário usa autorização clínica própria.":"Concessões por unidade e ação.";
    return form({...page,fields},{title:"Perfil e contexto de exemplo",values:["Técnico",branchName[branch]],submit:"Ver prévia do perfil"})+
      '<section class="surface table-surface"><div class="surface-header"><div><h2>Matriz de permissões</h2><p>Técnico · '+escape(branchName[branch])+'</p></div>'+tag("Ordens atribuídas","info")+'</div>'+
      '<div class="table-scroll"><table class="permissions-table"><thead><tr><th scope="col">Recurso</th>'+scales.map(scale=>'<th scope="col">'+scale+'</th>').join("")+'</tr></thead><tbody>'+groups+'</tbody></table></div>'+
      '<div class="table-footer"><span>'+note+'</span>'+action("Prévia de revisão","button secondary","check")+'</div></section>';
  }

  function fieldMode() {
    const f = activeSegment.fixture;
    const tools = [
      ["campo-checklist","Checklist","shield","Conferir tarefas e observações"],
      ["campo-fotos","Fotos","image","Prévia de evidências da visita"],
      ["campo-assinatura","Assinatura","signature","Prévia de coleta de assinatura"],
      ["campo-status","Status","flag","Demonstrar andamento da tarefa"],
      ["sincronizacao","Sincronização","refresh","Ver fila, conflito e revogação"]
    ];
    return heading("Modo de campo",activeSegment.job+" · "+displayCase(f.code),
      plainButton(off?"Simular reconexão":"Simular modo offline",'data-connectivity',"button primary",off?"refresh":"offline"))+
      '<section class="surface field-banner"><span class="field-device">'+icon("device")+'</span><div><h2>Atividade atribuída</h2><p>'+escape(f.client)+" · "+escape(f.place)+'</p><strong>'+escape(f.asset)+'</strong></div>'+
      (off?tag("Modo offline de exemplo","warning"):tag("Conectado na demonstração","success"))+'</section>'+
      '<div class="public-grid field-tools">'+tools.map(([id,label,symbol,note])=>'<a class="surface field-card" href="'+escape(href(id))+'"><span class="shortcut-icon">'+icon(symbol)+'</span><h3>'+label+'</h3><p>'+note+'</p>'+icon("arrow")+'</a>').join("")+'</div>';
  }

  function signature(page) {
    const example = '<div class="signature-field wide"><span>Área de assinatura</span><div><span class="signature-stroke">Assinatura de exemplo</span></div>'+
      plainButton("Alternar traço de exemplo",'data-signature-toggle',"button secondary","signature")+'</div>';
    return form(page,{title:"Coleta de assinatura",extra:example});
  }

  function availableVariants(page) {
    return variants(page).filter(([route])=>!(role==="tecnico"&&["ordens","quadro"].includes(page.id)&&route==="novo"));
  }

  function visibleActions(page) {
    return page.actions.filter(label=>role!=="tecnico"||!/\b(csv|pdf)\b|export/i.test(label));
  }

  function companyOptions(item, selected="") {
    return branchesAllowed(item).map(unit=>'<option value="'+unit.id+'"'+(selected===unit.id?" selected":"")+'>'+escape(unit.name)+'</option>').join("");
  }

  function catalogPage() {
    const assigned=activeSpace.pages.filter(mayOpen);
    const variantCount=assigned.reduce((total,page)=>total+availableVariants(page).length,0);
    const blocks=activeSpace.groups.map(group=>{
      const pages=group.pages.filter(mayOpen);
      if(!pages.length)return "";
      return '<details data-catalog-space="'+escape(group.title)+'" class="catalog-space"><summary><span class="catalog-root-icon">'+icon(group.icon)+'</span>'+
        '<div><strong>'+escape(group.title)+'</strong><small>'+pages.length+' telas</small></div>'+icon("chevron")+'</summary>'+
        '<div class="catalog-sections"><section class="catalog-group">'+pages.map(page=>
        '<div class="catalog-line" data-catalog-row data-keywords="'+escape(normalize(group.title+" "+page.title))+'"><a href="'+escape(href(page.id))+'">'+icon(page.icon||group.icon)+escape(page.title)+'</a><span class="catalog-variants">'+
        availableVariants(page).map(([route,label])=>a(label,href(page.id,{variant:route}),"variant-link")).join("")+'</span></div>'
      ).join("")+'</section></div></details>';
    }).join("");
    return heading("Mapa de telas",activeSegment.title+" · "+assigned.length+" telas principais · "+variantCount+" detalhes e formulários",
      a("Visão geral",href("painel"),"button secondary","back"))+
      '<div class="surface catalog-filters"><label class="table-search">'+icon("search")+'<input type="search" data-catalog-query placeholder="Buscar neste sistema" aria-label="Buscar neste sistema"></label>'+
      plainButton("Expandir seções",'data-expand-catalog',"button secondary","grid")+'</div><div class="catalog-list">'+blocks+'<div class="surface empty-catalog" hidden>Nenhuma tela para este recorte.</div></div>';
  }

  function contextPage() {
    const items=companiesAllowed();
    const cards=items.map(item=>'<button type="button" data-pick-company="'+item.id+'" class="company-option'+(item===company?" chosen":"")+'" aria-pressed="'+(item===company)+'"><span class="shortcut-icon">'+icon("building")+'</span>'+
      '<span><strong>'+escape(item.name)+'</strong><small>'+escape(item.branches[0].city)+' · '+branchesAllowed(item).length+' '+(branchesAllowed(item).length===1?"unidade autorizada":"unidades autorizadas")+'</small></span>'+icon("check")+'</button>').join("");
    return '<div class="context-screen"><header class="entry-top"><a class="public-brand" href="'+escape(href(null,{space:publicSpace}))+'">'+mark()+
      '<span><b>tonni<span>.</span></b><small>tecnologia</small></span></a>'+tag(roleName[role],"info")+'</header>'+
      '<main id="conteudo" tabindex="-1" class="context-main"><div class="context-hero">'+spaceIcon(activeSegment,"big")+'<div><span>'+
      escape(activeSegment.title)+'</span><h1>Empresa e filial</h1><p>Selecione o contexto de trabalho.</p></div></div>'+
      '<section class="surface context-selector"><form data-form="context"><input type="hidden" name="empresa" value="'+company.id+'">'+
      '<div class="context-company-list"><h2>Empresas autorizadas</h2>'+cards+'</div>'+
      '<div class="context-branch-row"><label for="unit-choice">Unidade</label><select id="unit-choice" name="unidade">'+companyOptions(company,branch)+'</select></div>'+
      '<div class="form-footer">'+(session.ready?a("Voltar ao painel",href("painel"),"button secondary","back"):'<button type="button" class="button secondary" data-sign-out>Voltar ao login</button>')+
      '<button type="submit" class="button primary">Abrir ambiente '+icon("arrow")+'</button></div></form></section></main></div>';
  }

  function accessBlocked(page, clinical = false) {
    const title=clinical?"Acesso clínico restrito":"Acesso reservado ao administrador";
    const note=clinical?"O prontuário requer autorização clínica na empresa atual.":"Perfil em exibição · "+roleName[role];
    return '<section class="surface restricted-panel"><span class="restricted-icon">'+icon("lock")+'</span><h2>'+title+'</h2><p>'+escape(note)+'</p>'+
      '<div class="related-list">'+(clinical?plainButton("Demonstrar autorização clínica",'data-grant-clinical',"button primary","shield"):"")+
      a("Voltar à visão geral",href("painel"),"button secondary","back")+'</div></section>';
  }

  function valuesForEdit(page, row) {
    const vals = page.fields.map(field=>{
      if (["file","password","email","tel","date","time","datetime-local","number","color"].includes(field.type)) return "";
      if (field.type==="select") return field.choices[0]||"";
      if (field.type==="check") return false;
      const label = normalize(field.label);
      const index = page.columns.findIndex(col=>normalize(col)===label || label.startsWith(normalize(col)+" "));
      return index>=0?row[index]||"":"";
    });
    return vals;
  }

  function formVariant(page) {
    const edit = current.variant === "editar";
    const rows = dataRows(page);
    if (edit && !rows[current.index]) return missingRecord(page);
    const row = rows[current.index] || [];
    return heading((edit?"Editar registro · ":"")+page.title,edit?row[0]||"Registro de exemplo":"Formulário de demonstração",
      a("Voltar à tela",href(page.id,{guide:current.guide}),"button secondary","back"))+
      guideBar()+form(page,{title:edit?"Revisar informações":"Dados do formulário",values:edit?valuesForEdit(page,row):undefined,
        submit:edit?"Prévia de alterações":"Ver prévia do formulário",cancel:href(page.id,{guide:current.guide})})+contextLinks(page);
  }

  function detail(page) {
    const rows = dataRows(page);
    const index = current.index;
    if (!rows[index]) return missingRecord(page);
    const row = rows[index];
    const hasEdit = variants(page).some(([route])=>route.startsWith("editar"));
    const status = page.columns.some(col=>/situação|status/i.test(col))?tag(row?.at(-1)||"Em revisão"):"";
    const fields = page.columns.map((label,i)=>'<div><dt>'+escape(label)+'</dt><dd>'+escape(row[i]||"—")+'</dd></div>').join("");
    const ticket = page.id==="chamados"?supportTickets()[index]:null;
    const summary = '<dl class="detail-data">'+fields+'</dl>';
    const panels = ticket?'<div class="detail-tab-content">'+summary+'</div>'+supportConversation(ticket):
      '<div class="tabs detail-tabs" role="group" aria-label="Seções do registro">'+["Resumo","Histórico","Anexos"].map((label,i)=>plainButton(label,'data-detail-tab="'+i+'" aria-pressed="'+(!i)+'"',"tab"+(i?"":" selected"))).join("")+
      '</div><section class="detail-tab-content" data-detail-content="0">'+summary+'</section>'+
      '<section class="detail-tab-content" data-detail-content="1" hidden><ol class="timeline"><li><span class="timeline-point"></span><strong>Registro de exemplo criado</strong><p>27/11/2026 · '+escape(branchName[branch])+'</p></li><li><span class="timeline-point"></span><strong>Revisão demonstrativa</strong><p>'+escape(rolePerson[role])+'</p></li></ol></section>'+
      '<section class="detail-tab-content attachments" data-detail-content="2" hidden><span class="attachment-mark">'+icon("file")+'</span><div><strong>Evidência de exemplo</strong><p>Prévia do anexo no contexto atual</p></div>'+action("Abrir prévia de anexo","button secondary","file")+'</section>';
    return heading(row[0],ticket?ticket.subject:page.title,a(ticket?"Voltar aos chamados":"Voltar à tela",href(page.id,{guide:current.guide}),"button secondary","back")+
      (hasEdit?a("Editar prévia",href(page.id,{variant:"editar/"+index,guide:current.guide}),"button primary","settings"):""))+
      guideBar()+'<div class="detail-layout"><section class="surface detail-panel"><div class="surface-header"><h2>'+(ticket?"Dados do chamado":"Dados do registro")+'</h2>'+status+'</div>'+panels+'</section>'+
      '<aside class="surface detail-side"><div class="surface-header"><h2>Contexto</h2></div><dl class="context-info"><dt>Empresa</dt><dd>'+escape(company.name)+'</dd><dt>Segmento</dt><dd>'+escape(activeSpace.title)+'</dd><dt>Filial</dt><dd>'+escape(branchName[branch])+'</dd></dl>'+
      '<div class="stack-controls">'+visibleActions(page).map(label=>action(label)).join("")+'</div></aside></div>'+contextLinks(page);
  }

  function missingRecord(page) {
    return heading(page.title)+'<section class="surface restricted-panel"><span class="restricted-icon">'+icon("lock")+
      '</span><h2>Registro indisponível neste contexto</h2>'+a("Voltar à tela",href(page.id),"button secondary","back")+'</section>';
  }

  function auth(page) {
    const descriptions = {login:"Entre com um perfil de exemplo para conhecer o sistema.",mfa:"Prévia do segundo fator de autenticação.",recuperacao:"Veja como seria a recuperação de uma conta deste produto.",convite:"Prévia de acesso por convite da empresa."};
    const links = allowedRelated(page).map(item=>a(item.title,href(item.id),"text-link")).join("");
    const quick = activeSegment.quick.slice(0,3).map(id=>getPage(activeSpace,id).title);
    let visual='<div class="auth-art" aria-hidden="true"><i></i><i></i><i></i><i></i>';
    visual+='<img src="'+escape(base+"assets/marcas/"+activeSegment.id+"/simbolo.png")+'" alt="">';
    visual+='</div>';
    return '<main id="conteudo" class="auth-layout branded-auth" tabindex="-1" style="'+spaceStyle(activeSegment)+'"><section class="auth-aside">'+
      '<a class="brand commercial-brand" href="'+escape(href(null,{space:publicSpace}))+'">'+spaceIcon(activeSegment)+'<span class="brand-name">tonni<span class="brand-dot">.</span><small>'+escape(activeSegment.label)+'</small></span></a>'+
      visual+'<div class="auth-aside-copy"><h2>'+escape(activeSegment.headline)+'</h2><p>'+escape(activeSegment.caption)+'</p>'+
      '<div class="auth-feature-list">'+quick.map(text=>'<span>'+icon("check")+escape(text)+'</span>').join("")+'</div></div></section>'+
      '<section class="auth-main"><div class="auth-content">'+a("Catálogo de sistemas",href(null,{space:publicSpace}),"text-link","back")+'<h1>'+escape(page.title)+'</h1><p>'+escape(descriptions[page.id])+'</p>'+
      form(page,{title:page.id==="login"?"Acesso de demonstração":"Dados de demonstração",mode:"auth-"+page.id,
        values:page.id==="login"?["operacao@exemplo.test","demo-tonni","Administrador"]:[]})+'<div class="auth-links">'+links+'</div></div></section></main>'+
      '<dialog class="dialog" id="preview" aria-labelledby="dialog-title"></dialog><div class="toast" id="toast" role="status" aria-live="polite"></div>';
  }

  function renderPage(page) {
    if (page.kind==="dashboard") return dashboard();
    if (page.kind==="guide") return guide();
    if (page.kind==="catalog") return catalogPage();
    if (page.kind==="offline") return fieldMode();
    if (!mayOpen(page) || (page.clinical && !session.clinical)) return heading(page.title)+guideBar()+accessBlocked(page,Boolean(page.clinical));
    if (current.variant==="novo" && role==="tecnico" && ["ordens","quadro"].includes(page.id)) return heading(page.title)+accessBlocked(page);
    if (current.variant==="detalhe" && availableVariants(page).some(([path])=>path.startsWith("detalhe"))) return detail(page);
    if (current.variant && availableVariants(page).some(([path])=>path.startsWith(current.variant)) && page.fields.length) return formVariant(page);
    const views = {
      report, board, calendar, document:documentPage, timeline, integration, map:routeMap, monitor, calculator,
      portal, assistant:assistantPage, matrix:permissions, context:contextPage, signature, form, list:table
    };
    return standardHeader(page)+guideBar()+(views[page.kind]||table)(page)+contextLinks(page);
  }

  function render() {
    if (!activeSegment) {
      document.title="Sistemas de gestão | Tonni Tecnologia";
      app.innerHTML=home();
      return;
    }
    const next=locationRoute();
    if (current?.page.id !== next.page.id) scenario=0;
    current=next;
    document.title = current.page.title+" | Tonni "+activeSegment.label;
    document.documentElement.style.setProperty("--accent",activeSegment.blue);
    document.documentElement.style.setProperty("--accent-soft",activeSegment.pale);
    document.documentElement.style.setProperty("--product-blue",activeSegment.blue);
    document.documentElement.style.setProperty("--product-dark",activeSegment.dark);
    document.documentElement.style.setProperty("--product-orange",activeSegment.orange);
    if (current.page.kind==="auth") app.innerHTML=auth(current.page);
    else if (current.page.kind==="context") app.innerHTML=contextPage();
    else app.innerHTML=shell(renderPage(current.page));
    drawCharts();
    if (current.page.id==="chamados" && supportNotice) {
      showToast(supportNotice);
      supportNotice="";
    }
  }

  function drawCharts() {
    for (const canvas of document.querySelectorAll("canvas[data-chart]")) {
      const box = canvas.getBoundingClientRect();
      if (!box.width || !box.height) continue;
      const dpi = Math.min(window.devicePixelRatio || 1,2);
      canvas.width = Math.round(box.width*dpi);
      canvas.height = Math.round(box.height*dpi);
      const ctx = canvas.getContext("2d");
      ctx.scale(dpi,dpi);
      const w = box.width;
      const h = box.height;
      if (canvas.dataset.chart==="map") {
        paintMap(ctx,w,h);
      } else {
        const kind = canvas.dataset.chart;
        const hero = kind==="hero";
        const color = hero?"#9ad9ff":activeSegment?.blue||"#216db0";
        const values = kind==="monitor"?[.59,.55,.63,.43,.49,.64,.56,.71]:company?.id==="empresa-b"?[.34,.42,.38,.6,.53,.71,.78,.83]:[.25,.37,.35,.57,.55,.77,.75,.91];
        paintLine(ctx,w,h,values,color,hero);
      }
    }
  }

  function paintLine(ctx,w,h,values,color,hero) {
    const pad = 12;
    const floor = h-12;
    ctx.clearRect(0,0,w,h);
    ctx.lineWidth = 1;
    ctx.strokeStyle = hero?"#ffffff29":"#e2ebe9";
    for (let i=0;i<4;i++) {
      const y = pad+i*(h-24)/3;
      ctx.beginPath();
      ctx.moveTo(pad,y);
      ctx.lineTo(w-pad,y);
      ctx.stroke();
    }
    const points = values.map((v,i)=>[pad+i*(w-pad*2)/(values.length-1), floor-v*(h-24)]);
    const curve = () => {
      ctx.moveTo(...points[0]);
      for (let i=1;i<points.length;i++) {
        const [x,y] = points[i];
        const [lastX,lastY] = points[i-1];
        const m = (lastX+x)/2;
        ctx.bezierCurveTo(m,lastY,m,y,x,y);
      }
    };
    const fill = ctx.createLinearGradient(0,0,0,h);
    fill.addColorStop(0,color+"4d");
    fill.addColorStop(1,color+"00");
    ctx.beginPath(); curve(); ctx.lineTo(points.at(-1)[0],floor); ctx.lineTo(points[0][0],floor);
    ctx.closePath(); ctx.fillStyle=fill; ctx.fill();
    ctx.beginPath(); curve(); ctx.lineWidth=2.5; ctx.strokeStyle=color; ctx.stroke();
    const [x,y]=points.at(-1);
    ctx.fillStyle=hero?"#d4ffdf":color; ctx.beginPath(); ctx.arc(x,y,4.5,0,Math.PI*2); ctx.fill();
  }

  function paintMap(ctx,w,h) {
    ctx.clearRect(0,0,w,h);
    ctx.fillStyle="#f2f5ec";
    ctx.fillRect(0,0,w,h);
    const river = ctx.createLinearGradient(0,0,w,h);
    river.addColorStop(0,"#e1f2f6"); river.addColorStop(1,"#cce8ef");
    ctx.fillStyle=river;
    ctx.beginPath(); ctx.moveTo(w*.69,0); ctx.bezierCurveTo(w*.41,h*.27,w*.99,h*.46,w*.71,h);ctx.lineTo(w*.83,h);
    ctx.bezierCurveTo(w,h*.56,w*.52,h*.31,w*.81,0);ctx.closePath();ctx.fill();
    ctx.strokeStyle="#fff";ctx.lineWidth=8;
    for(let i=0;i<8;i++){ctx.beginPath();ctx.moveTo(0,i*h/7);ctx.lineTo(w,i*h/7-h*.16);ctx.stroke();}
    for(let i=0;i<11;i++){ctx.beginPath();ctx.moveTo(i*w/9,0);ctx.lineTo(i*w/9-w*.20,h);ctx.stroke();}
    const d=[[.16,.72],[.25,.72],[.28,.52],[.43,.45],[.47,.57],[.62,.62]];
    ctx.strokeStyle=activeSegment?.color||"#247767";ctx.lineWidth=4;ctx.lineCap="round";ctx.lineJoin="round";
    ctx.beginPath();d.forEach(([x,y],i)=>i?ctx.lineTo(x*w,y*h):ctx.moveTo(x*w,y*h));ctx.stroke();
  }


  function searchMatches(query) {
    const value=normalize(query);
    const result=[];
    for(const page of activeSpace.pages) {
      if(!mayOpen(page)||page.kind==="auth")continue;
      if(!value&&!["painel","mapa","fluxo","relatorios","campo"].includes(page.id))continue;
      const contextName=groupByPage(activeSpace,page.id)?.title||"";
      if(value&&!normalize(page.title+" "+contextName+" "+page.id).includes(value))continue;
      result.push({space:activeSpace,page,contextName});
      if(result.length===24)break;
    }
    return result;
  }

  function showSearchResults(query) {
    const area = document.querySelector("#search-results");
    if (!area) return;
    const found = searchMatches(query);
    area.innerHTML = found.length?found.map(({space,page,contextName})=>
      '<a class="search-result" href="'+escape(href(page.id,{space}))+'"><span class="shortcut-icon">'+icon(page.icon||space.icon)+'</span><span><strong>'+escape(page.title)+'</strong><small>'+escape(space.title)+" · "+escape(contextName)+'</small></span>'+icon("arrow")+'</a>'
    ).join(""):'<p class="empty-search">Nenhuma tela encontrada.</p>';
  }

  function openSearch() {
    const dialog = document.querySelector("#search-dialog");
    if (!dialog) return;
    dialog.innerHTML = '<div class="dialog-heading"><h2 id="search-dialog-title">Buscar telas</h2>'+plainButton("",'data-close-dialog aria-label="Fechar"',"icon-button","close")+'</div>'+
      '<label class="table-search search-input">'+icon("search")+'<input type="search" data-search-query placeholder="Exemplo: PMOC, devoluções ou permissões" aria-label="Buscar telas" autofocus></label><div id="search-results" class="search-results"></div>'+
      '<div class="search-dialog-footer"><span><kbd>Esc</kbd> para fechar</span>'+a("Ver mapa completo",href("mapa"),"text-link","arrow")+'</div>';
    showSearchResults("");
    if (!dialog.open) dialog.showModal();
    dialog.querySelector("input").focus();
  }

  function previewFor(label, page) {
    const key = normalize(label);
    if (/conflito|concorrente/.test(key)) return {
      status:"Conflito", steps:["Alteração anterior encontrada","Revisão necessária","Encaminhar ao responsável"],
      summary:"Exemplo de conflito entre dois registros que usam a mesma versão ou disponibilidade."
    };
    if (/revogac/.test(key)) return {
      status:"Acesso revogado", steps:["Atribuição alterada","Permissão reavaliada","Fila local restrita"],
      summary:"Exemplo de uma operação de campo que perdeu a autorização antes da sincronização."
    };
    if (/reconex|sincroni/.test(key)) return {
      status:"Sincronizado", steps:["Rede disponível","Checklist e foto recebidos","Alteração com conflito em revisão"],
      summary:"Exemplo de retorno da fila após a conexão ser restabelecida."
    };
    if (/esocial|transmiss|homolog|protocolo/.test(key) || /esocial|homologacao/.test(page.id)) return {
      status:"Homologação", steps:["Rascunho revisado","Retorno demonstrativo","Protocolo DEMO-0042"],
      summary:"Exemplo de retorno do conector e histórico da operação."
    };
    if (/cl[ií]nic|prontuar/.test(key)) return {
      status:"Acesso de exemplo", steps:["Autorização específica","Consulta registrada","Histórico disponível"],
      summary:"Amostra demonstrativa de acesso autorizado e auditoria."
    };
    if (/estoque|baixa|pecas|vasilhame|troca/.test(key)) return {
      status:"Em revisão", steps:["Identificar origem","Conferir itens e quantidades","Visualizar saldo de exemplo"],
      summary:"Exemplo de conferência dos movimentos vinculados ao registro."
    };
    if (/pagamento|cobranc|recebimento|estorno|conciliac/.test(key)) return {
      status:"Em revisão", steps:["Conferir origem","Revisar valor e forma","Exibir resultado de exemplo"],
      summary:"Exemplo de revisão financeira no contexto selecionado."
    };
    if (/exporta|pdf|impress|emissa|termo|certificad|documento|laudo|assinatura/.test(key)) return {
      status:"Amostra", steps:["Identificar registro","Revisar modelo e contexto","Prévia disponível"],
      summary:"Modelo de saída com os dados fictícios da tela atual."
    };
    if (/checklist|evidencia|foto/.test(key)) return {
      status:"Em revisão", steps:["Identificar atendimento","Conferir evidências","Revisar checklist"],
      summary:"Exemplo de evidências e condições de conclusão da atividade."
    };
    if (/publicac|aprov|convers|finaliza|conclus|confirm|aceite/.test(key)) return {
      status:"Em revisão", steps:["Revisar pré-requisitos","Verificar responsável","Visualizar próxima etapa"],
      summary:"Exemplo da transição de estado no fluxo deste segmento."
    };
    if (/recupera/.test(key)) return {
      status:"Amostra", steps:["Solicitação de exemplo","Mensagem ilustrativa","Retorno à tela de login"],
      summary:"Prévia da confirmação de recuperação de acesso."
    };
    if (/filtros|recorte/.test(key)) return {
      status:"Amostra", steps:["Definir período","Revisar segmento e filial","Consultar indicadores de exemplo"],
      summary:"Prévia do recorte aplicado aos dados demonstrativos."
    };
    return {
      status:"Demonstração", steps:["Revisar dados","Conferir contexto","Ver próxima etapa"],
      summary:"Amostra de "+page.title.toLocaleLowerCase("pt-BR")+" no ambiente atual."
    };
  }

  function openPreview(label, values = []) {
    const dialog = document.querySelector("#preview");
    if (!dialog) return;
    const { status, steps, summary } = previewFor(label,current.page);
    const previewRows = values.slice(0,6).map(([key,value])=>
      '<div><dt>'+escape(key)+'</dt><dd>'+escape(value)+'</dd></div>'
    ).join("");
    const related = allowedRelated(current.page)[0];
    dialog.innerHTML = '<div class="dialog-heading"><h2 id="dialog-title">'+escape(label)+'</h2>'+plainButton("",'data-close-dialog aria-label="Fechar"',"icon-button","close")+'</div>'+
      '<div class="dialog-body">'+tag(status)+'<p>'+escape(summary)+'</p>'+
      (previewRows?'<dl class="detail-data preview-data">'+previewRows+'</dl>':"")+
      '<ol class="preview-steps">'+steps.map((step,i)=>'<li><span class="step-pill">'+(i+1)+'</span>'+escape(step)+'</li>').join("")+'</ol>'+
      '<p class="preview-context">'+escape(company.name)+' · '+escape(branchName[branch])+' · Dados fictícios</p></div>'+
      '<div class="dialog-footer">'+(related?a(related.title,href(related.id),"button secondary","arrow"):"")+plainButton("Fechar prévia",'data-close-dialog',"button primary","check")+'</div>';
    if (!dialog.open) dialog.showModal();
  }

  function supportPicker(id) {
    return '<div class="support-picker wide"><div class="support-picker-controls"><input class="sr-only" type="file" id="'+id+'" data-support-files multiple aria-describedby="'+id+'-hint">'+
      '<label class="button secondary" for="'+id+'">'+icon("file")+'Anexar imagens e arquivos</label><span id="'+id+'-hint">Opcional · Até 3 MB no total</span></div>'+
      '<ul class="support-selected-files" aria-label="Arquivos selecionados" data-selected-files hidden></ul><p class="support-file-error" role="alert" data-file-error></p></div>';
  }

  function openSupport() {
    const dialog = document.querySelector("#support-dialog");
    if (!dialog || dialog.open) return;
    dialog.innerHTML = '<div class="dialog-heading"><div class="support-heading"><span class="support-mark">'+icon("headset")+'</span>'+
      '<div><small>Suporte Técnico</small><h2 id="support-title">Abrir chamado</h2></div></div>'+
      plainButton("",'data-close-dialog aria-label="Fechar"',"icon-button","close")+'</div>'+
      '<div class="support-context" id="support-context">'+icon("building")+'<span>'+escape(company.name)+' · '+escape(branchName[branch])+'</span></div>'+
      '<form data-form="support"><div class="form-grid">'+
      '<div class="form-field wide"><label for="support-subject">Assunto <span>*</span></label><input id="support-subject" name="assunto" required maxlength="100" placeholder="Resuma o que aconteceu" autofocus></div>'+
      '<div class="form-field"><label for="support-category">Categoria</label><select id="support-category" name="categoria"><option>Funcionamento do sistema</option><option>Dúvida de uso</option><option>Acesso e permissões</option><option>Sugestão</option></select></div>'+
      '<div class="form-field"><label for="support-priority">Prioridade</label><select id="support-priority" name="prioridade"><option>Baixa</option><option selected>Normal</option><option>Alta</option></select></div>'+
      '<div class="form-field wide"><label for="support-body">Descrição <span>*</span></label><textarea id="support-body" name="descricao" required maxlength="1200" rows="3" placeholder="Diga em qual tela ocorreu e quais passos você seguiu."></textarea></div>'+
      supportPicker("support-files")+'</div>'+
      '<p class="support-hint">Demonstração. O chamado fica salvo nesta aba.</p><div class="dialog-footer">'+
      a("Ver chamados",href("chamados"),"button secondary","file")+
      '<button class="button primary" type="submit">'+icon("plus")+'Abrir chamado</button></div></form>';
    dialog.showModal();
  }

  function updateSupportSelection(form) {
    const files=supportSelections.get(form)||[];
    const list=form.querySelector("[data-selected-files]");
    list.hidden=!files.length;
    list.innerHTML=files.map((file,index)=>'<li>'+icon(previewImageTypes.has(file.type)?"image":"file")+'<span class="support-file-info"><strong>'+escape(file.name)+'</strong><small>'+attachmentSize(file.size)+'</small></span>'+
      plainButton("",'data-remove-attachment="'+index+'" aria-label="Remover '+escape(file.name)+'" title="Remover anexo"',"icon-button","close")+'</li>').join("");
    form.querySelector("[data-file-error]").textContent=files.reduce((size,file)=>size+file.size,0)>supportAttachmentLimit?"Os anexos somam mais de 3 MB. Remova um arquivo para continuar.":"";
  }

  function readSupportAttachment(file) {
    return new Promise((resolve,reject)=>{
      const reader=new FileReader();
      reader.addEventListener("load",()=>resolve({name:file.name,type:file.type,size:file.size,data:reader.result.split(",",2)[1]}),{once:true});
      reader.addEventListener("error",reject,{once:true});
      reader.readAsDataURL(file);
    });
  }

  async function submitSupportForm(form) {
    const submit=form.querySelector('[type="submit"]');
    if (submit.disabled) return;
    const replying=form.dataset.form==="support-reply";
    const subject=form.elements.namedItem("assunto");
    const description=form.elements.namedItem("descricao");
    if (subject) subject.value=subject.value.trim();
    description.value=description.value.trim();
    if (!form.reportValidity()) return;
    const error=form.querySelector("[data-file-error]");
    updateSupportSelection(form);
    if (error.textContent) return;
    const files=supportSelections.get(form)||[];
    const values=new FormData(form);
    const dialog=form.closest("dialog");
    const key=supportKey();
    const route=location.hash;
    const text=description.value;
    const author=rolePerson[role];
    let attachments=[];
    if (files.length) {
      const picker=form.querySelector("[data-support-files]");
      submit.disabled=true;
      picker.disabled=true;
      form.setAttribute("aria-busy","true");
      try {
        attachments=await Promise.all(files.map(readSupportAttachment));
      } catch {
        error.textContent="Houve um erro ao ler os anexos. Selecione os arquivos novamente.";
        return;
      } finally {
        submit.disabled=false;
        picker.disabled=false;
        form.removeAttribute("aria-busy");
      }
      if (!form.isConnected || (dialog && !dialog.open) || supportKey()!==key || location.hash!==route) return;
    }
    const now=new Date();
    const timeZone="America/Sao_Paulo";
    const time=now.toLocaleDateString("pt-BR",{timeZone})+" · "+now.toLocaleTimeString("pt-BR",{timeZone,hour:"2-digit",minute:"2-digit"});
    const protocol=supportProtocol(replying?current.index:supportTickets().length);
    const state=supportState();
    const next=replying?{
      ...state,replies:{...state.replies,[protocol]:[...(state.replies[protocol]||[]),{author,time,text,attachments}]}
    }:{
      ...state,tickets:[...state.tickets,{subject:values.get("assunto"),category:values.get("categoria"),priority:values.get("prioridade"),status:"Aberto",description:text,author,opened:time,updated:time,attachments}]
    };
    try {
      window.sessionStorage.setItem(key,JSON.stringify(next));
    } catch (storageError) {
      if (attachments.length || storageError.name==="QuotaExceededError") {
        error.textContent=attachments.length?"O navegador ficou sem espaço para salvar estes anexos. Reduza a seleção ou abra uma nova aba de demonstração.":"O navegador ficou sem espaço para salvar. Abra uma nova aba de demonstração.";
        return;
      }
    }
    supportCache.set(key,next);
    if (replying) {
      render();
      document.querySelector(".support-thread > :last-child")?.focus();
      showToast("Resposta registrada na demonstração.");
      return;
    }
    dialog.close();
    supportNotice="Chamado "+protocol+" registrado na demonstração.";
    navigate(href("chamados"));
  }

  function updateTable(area) {
    const query = normalize(area.querySelector("[data-table-query]")?.value || "");
    const status = area.querySelector("[data-table-status]")?.value || "";
    const unit = document.querySelector("[data-report-unit]")?.value || "";
    const rows = Array.from(area.querySelectorAll("[data-record]"));
    let count = 0;
    for (const row of rows) {
      const visible = normalize(row.textContent).includes(query) && (!status || row.dataset.status===status) && (!unit || row.querySelector('th')?.textContent===unit);
      row.hidden = !visible;
      if (visible) count++;
    }
    area.querySelector("[data-empty]").hidden = count > 0;
    area.querySelector("[data-filter-count]").textContent = count+" "+(count===1?"registro":"registros");
  }

  function updateCatalog() {
    const query = normalize(document.querySelector("[data-catalog-query]")?.value || "");
    const selected = document.querySelector("[data-catalog-selector]")?.value || "";
    let count = 0;
    for (const group of document.querySelectorAll("[data-catalog-space]")) {
      const showSpace = !selected || selected===group.dataset.catalogSpace;
      let matches = 0;
      for (const row of group.querySelectorAll("[data-catalog-row]")) {
        const visible = showSpace && row.dataset.keywords.includes(query);
        row.hidden = !visible;
        if (visible) matches++;
      }
      group.querySelectorAll(".catalog-group").forEach(item=>{
        item.hidden = !Array.from(item.querySelectorAll("[data-catalog-row]")).some(row=>!row.hidden);
      });
      group.hidden = !matches;
      if (matches && (query || selected)) group.open=true;
      count += matches;
    }
    const empty = document.querySelector(".empty-catalog");
    if (empty) empty.hidden = count > 0;
  }

  function showToast(message) {
    const toast = document.querySelector("#toast");
    if (!toast) return;
    toast.textContent = message;
    toast.classList.add("visible");
    window.clearTimeout(showToast.timer);
    showToast.timer = window.setTimeout(()=>toast.classList.remove("visible"),2500);
  }

  function setNavigation(next) {
    openNav = next;
    document.querySelector(".workspace")?.classList.toggle("nav-open",openNav);
  }

  document.addEventListener("click", event => {
    const target = event.target;
    if (!(target instanceof Element)) return;
    if(target.closest('[data-scroll-catalog]')) {
      event.preventDefault();
      document.querySelector('#sistemas')?.scrollIntoView({behavior:'smooth'});
      return;
    }
    if (target.closest(".skip-link")) {
      event.preventDefault();
      document.querySelector("#conteudo")?.focus();
      return;
    }
    if (target.closest("[data-open-search]")) openSearch();
    if (target.closest("[data-open-support]")) openSupport();
    const removeFile=target.closest("[data-remove-attachment]");
    if (removeFile) {
      const form=removeFile.closest("form");
      if (form.hasAttribute("aria-busy")) return;
      supportSelections.get(form).splice(Number(removeFile.dataset.removeAttachment),1);
      updateSupportSelection(form);
      form.querySelector("[data-support-files]").focus();
      return;
    }
    const changeUnit=target.closest("[data-switch-unit]");
    if(changeUnit) {
      switchUnit(changeUnit.dataset.switchUnit);
      return;
    }
    const card=target.closest("[data-pick-company]");
    if(card) {
      const item=companiesAllowed().find(entry=>entry.id===card.dataset.pickCompany);
      if(!item)return;
      document.querySelector('[name="empresa"]').value=item.id;
      document.querySelector("#unit-choice").innerHTML=companyOptions(item,item===company?branch:"");
      for(const option of document.querySelectorAll("[data-pick-company]")) {
        const picked=option===card;
        option.classList.toggle("chosen",picked);
        option.setAttribute("aria-pressed",String(picked));
      }
      return;
    }
    if(target.closest("[data-sign-out]")) {
      returnTo="";
      off=false;
      setSession(null);
      navigate("#/login");
      return;
    }
    if(target.closest("[data-grant-clinical], [data-revoke-clinical]")) {
      if(activeSegment.id==="sst"&&session?.ready) {
        setSession({...session,clinical:Boolean(target.closest("[data-grant-clinical]"))});
        render();
        showToast("Autorização clínica de exemplo atualizada.");
      }
      return;
    }
    if (target.closest("[data-nav-toggle]")) setNavigation(!openNav);
    if (target.closest("[data-nav-close]")) setNavigation(false);

    const close = target.closest("[data-close-dialog]");
    if (close) close.closest("dialog")?.close();
    if (target instanceof HTMLDialogElement) {
      const box = target.getBoundingClientRect();
      if (event.clientX<box.left||event.clientX>box.right||event.clientY<box.top||event.clientY>box.bottom) target.close();
    }

    const demo = target.closest("[data-demo]");
    if (demo) openPreview(demo.dataset.demo);

    const tabs = target.closest("[data-detail-tab]");
    if (tabs) {
      const selected = tabs.dataset.detailTab;
      document.querySelectorAll("[data-detail-tab]").forEach(tab=>{
        const match = selected===tab.dataset.detailTab;
        tab.classList.toggle("selected",match);
        tab.setAttribute("aria-pressed",String(match));
      });
      document.querySelectorAll("[data-detail-content]").forEach(panel=>panel.hidden=selected!==panel.dataset.detailContent);
    }

    const option = target.closest("[data-scenario]");
    if (option) {
      scenario = Number(option.dataset.scenario);
      render();
      document.querySelector('[data-scenario="'+scenario+'"]')?.focus();
    }

    if (target.closest("[data-signature-toggle]")) {
      document.querySelector(".signature-stroke")?.classList.toggle("signature-alt");
      showToast("Traço de exemplo alternado.");
    }
    if (target.closest("[data-connectivity]")) {
      off = !off;
      render();
      if (!off) openPreview("Simular reconexão");
    }
    const expander = target.closest("[data-expand-catalog]");
    if (expander) {
      const groups = [...document.querySelectorAll("[data-catalog-space]:not([hidden])")];
      const expand = groups.some(group=>!group.open);
      groups.forEach(group=>group.open=expand);
      expander.innerHTML=icon("grid")+(expand?"Recolher seções":"Expandir seções");
    }
    const link = target.closest("a");
    if (link) {
      link.closest("dialog")?.close();
      if (link.closest(".sidebar")) setNavigation(false);
    }
    document.querySelectorAll(".topbar details[open]").forEach(details=>{
      if (!details.contains(target)) details.open=false;
    });
  });

  document.addEventListener("input", event => {
    if (!(event.target instanceof Element)) return;
    if (event.target.matches("[data-search-query]")) showSearchResults(event.target.value);
    if (event.target.matches("[data-catalog-query]")) updateCatalog();
    if (event.target.matches("[data-table-query]")) updateTable(event.target.closest("[data-filter-area]"));
  });

  document.addEventListener("change", event => {
    const target = event.target;
    if (!(target instanceof Element)) return;
    if (target.matches("[data-report-unit]")) { const area=document.querySelector('[data-filter-area]'); if(area)updateTable(area); }
    if (target.matches("[data-table-status]")) updateTable(target.closest("[data-filter-area]"));
    if (target.matches("[data-period]")) showToast("Período escolhido para a prévia.");
    if (target.matches("[data-support-files]")) {
      const files=supportSelections.get(target.form)||[];
      for (const file of target.files) {
        if (!files.some(selected=>selected.name===file.name && selected.size===file.size && selected.lastModified===file.lastModified)) files.push(file);
      }
      supportSelections.set(target.form,files);
      target.value="";
      updateSupportSelection(target.form);
    }
    if (target.matches(".file-field input")) {
      const label = target.closest(".file-field").querySelector("span:not(.icon)");
      label.textContent = target.files?.[0]?.name || "Selecionar arquivo de exemplo";
    }
  });

  document.addEventListener("submit", event => {
    const formElement = event.target;
    if (!(formElement instanceof HTMLFormElement) || !formElement.matches("[data-form]")) return;
    event.preventDefault();
    const mode = formElement.dataset.form;
    if (mode==="support" || mode==="support-reply") {
      submitSupportForm(formElement);
      return;
    }
    if (["auth-login","auth-mfa","auth-convite"].includes(mode)) {
      const mockProfile=new FormData(formElement).get("Perfil de demonstração")==="Técnico"?"tecnico":"administrador";
      startDemo(mockProfile);
      return;
    }
    if (mode==="context") {
      const selection=new FormData(formElement);
      const item=companiesAllowed().find(entry=>entry.id===selection.get("empresa"));
      if(!item||!branchesAllowed(item).some(unit=>unit.id===selection.get("unidade")))return;
      const unit=selection.get("unidade");
      setSession({...session,company:item.id,branch:unit,ready:true,clinical:session.clinical&&item===company});
      off=false;
      scenario=0;
      finishEntry();
      return;
    }
    const values = [...new FormData(formElement)].filter(([key,value])=>
      typeof value==="string" && value.trim() && !/senha|email|e-mail|telefone|codigo/i.test(normalize(key))
    ).map(([key,value])=>[key,value.slice(0,100)]);
    openPreview(formElement.dataset.label, values);
  });

  document.addEventListener("keydown", event => {
    if ((event.ctrlKey||event.metaKey)&&event.key.toLowerCase()==="k" && !document.querySelector("#support-dialog[open]") && document.querySelector("#search-dialog")) {
      event.preventDefault();
      openSearch();
    } else if (event.key==="Escape" && openNav) {
      setNavigation(false);
    }
  });

  window.addEventListener("hashchange",()=>{
    setNavigation(false);
    render();
    window.scrollTo(0,0);
  });
  let resizeFrame;
  window.addEventListener("resize",()=>{
    cancelAnimationFrame(resizeFrame);
    resizeFrame=requestAnimationFrame(drawCharts);
  });
  render();
})();

