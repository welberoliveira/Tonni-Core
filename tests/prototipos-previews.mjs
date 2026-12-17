// Funções executadas pelo Chrome com o DOM do protótipo, sem acesso aos dados locais do usuário.
export async function auditPreviewCrud() {
  const waitFor = async (condition, message) => {
    const deadline = performance.now()+3000;
    while (performance.now()<deadline) {
      if (condition()) return;
      await new Promise(resolve=>setTimeout(resolve,8));
    }
    const validation = document.querySelector("main form input:invalid, main form select:invalid, main form textarea:invalid");
    const alert = document.querySelector(".tn-form-error:not([hidden])")?.textContent;
    const context = [location.hash,form()?.dataset.registro,document.querySelector(".tn-notice")?.textContent].filter(Boolean).join(" · ");
    throw new Error(message+" · "+context+(alert?" · "+alert:validation?" · "+validation.name+" "+validation.validationMessage:""));
  };
  async function go(hash) {
    if (location.hash===hash) return;
    const arrived = waitForHash(hash);
    location.hash = hash;
    await arrived;
  }
  async function follow(link) {
    const hash = link.getAttribute("href");
    if (location.hash===hash) return;
    const arrived = waitForHash(hash);
    link.click();
    await arrived;
  }
  function waitForHash(hash) {
    return new Promise(resolve=>{
      function onHash(event) {
        if (new URL(event.newURL).hash!==hash || location.hash!==hash) return;
        removeEventListener("hashchange",onHash);
        resolve();
      }
      addEventListener("hashchange",onHash);
    });
  }
  async function submitVisibleForm(element) {
    await new Promise(resolve=>requestAnimationFrame(resolve));
    if (!element?.isConnected) throw new Error("O formulário foi substituído antes do envio.");
    if (!element.checkValidity()) {
      const invalid = element.querySelector(":invalid");
      throw new Error("Preenchimento inválido · "+invalid?.name+" "+invalid?.validationMessage);
    }
    const submit = element.querySelector('[type=submit]');
    if (submit?.disabled) throw new Error("O formulário ainda está salvando.");
    let submitted = false;
    const observed = () => {submitted=true;};
    element.addEventListener("submit",observed,{once:true});
    submit.click();
    element.removeEventListener("submit",observed);
    if (!submitted || !submit.disabled) throw new Error("O evento de envio do formulário não iniciou a gravação.");
  }
  const form = () => document.querySelector('[data-form="inventario"]');
  const edit = () => document.querySelector("[data-iv-edit]");
  const remove = () => document.querySelector(".tn-actions:not(.tn-preview-row-actions) > [data-action=iv-delete]");
  const recordRow = id => document.querySelector('.tn-preview-records .tn-preview-row-actions[data-registro="'+id+'"]');
  const readPath = () => document.querySelector('[data-screen-id] .tn-evidence [aria-current="true"]')?.getAttribute("href");
  const result = {read:0,crud:0,operational:0,failures:[]};
  const note = text => document.querySelector(".tn-notice")?.textContent.includes(text);
  const visibleRoutes = new Map();
  await go("#/mapa");
  while (true) {
    for (const link of document.querySelectorAll('tbody a[href^="#/inventario/"]')) {
      const path = link.getAttribute("href");
      const id = path.split("?")[0];
      if (visibleRoutes.has(id)) throw new Error("A rota aparece duas vezes no Mapa de telas: "+id);
      visibleRoutes.set(id,path);
    }
    const next = Array.from(document.querySelectorAll(".tn-list-footer a")).find(link=>link.textContent==="Próxima");
    if (!next) break;
    await go(next.getAttribute("href"));
  }
  function fill(form,revision) {
    const radios = new Set();
    for (const input of form.elements) {
      if (!(input instanceof HTMLInputElement || input instanceof HTMLSelectElement || input instanceof HTMLTextAreaElement) || input.disabled) continue;
      if (input instanceof HTMLSelectElement) {
        const choices = Array.from(input.options).filter(option=>option.value && !option.disabled && !/^selecione|^escolha/i.test(option.value));
        if (choices.length) input.value = choices[Math.min(revision-1,choices.length-1)].value;
      } else if (input.type==="file") {
        if (revision===1 || input.required) {
          const files = new DataTransfer();
          files.items.add(new File(["Documento fictício para auditoria."],"auditoria.txt",{type:"text/plain"}));
          input.files = files.files;
        }
      } else if (input.type==="radio") {
        if (!radios.has(input.name)) {input.checked = true;radios.add(input.name);}
      } else if (input.type==="checkbox") input.checked = Boolean(input.required || revision===2);
      else if (input.type==="number" || input.type==="range") {
        const min = input.min==="" ? 0 : Number(input.min);
        const max = input.max==="" ? Infinity : Number(input.max);
        const step = input.step && input.step!=="any" ? Number(input.step) : 1;
        input.value = String(min+Math.max(0,Math.min(revision,Math.floor((max-min)/step)))*step);
      } else {
        const prepared = {
          date:"2026-10-09", month:"2026-10", time:"10:30", "datetime-local":"2026-10-09T10:30",
          email:"auditoria@example.invalid", tel:"(00) 00000-0000", password:"senha-de-teste", url:"https://example.invalid/",
        };
        const value = prepared[input.type] || revision+"A Auditoria";
        input.value = input.maxLength<0 ? value : value.slice(0,input.maxLength).trimEnd();
      }
    }
  }

  for (const system of window.TonniInventario) for (const screen of system.telas) {
    const key = "#/inventario/"+system.id+"/"+screen.id;
    const base = visibleRoutes.get(key);
    try {
      if (!base) throw new Error("Rota ausente no Mapa de telas.");
      await go(base);
      const view = document.querySelector("[data-screen-id]");
      if (view?.dataset.screenId!==screen.id || !view.querySelector("[data-example-context] dd")?.textContent.trim())
        throw new Error("A prévia não abriu com contexto fictício.");
      result.read++;
      const handoff = Array.from(view.querySelectorAll("h2")).find(title=>title.textContent==="Registros na rotina Tonni");
      if (handoff) {
        const links = Array.from(handoff.parentElement.querySelectorAll("a"));
        for (const link of links) {
          await go(link.getAttribute("href"));
          if (!document.querySelector("main h1") ||
              /Acesso restrito|indisponível/.test(document.querySelector("main h1").textContent))
            throw new Error("O atalho "+link.textContent+" não abriu a rotina.");
          if (link.textContent==="Abrir cadastro" && !document.querySelector('[data-form="novo"]'))
            throw new Error("O atalho do cadastro não abriu o formulário.");
        }
        await go(base);
        result.operational++;
      }
      const create = document.querySelector('[data-screen-id] a[href*="registro=novo"]');
      const normalize = text=>text.normalize("NFD").replace(/\p{Diacritic}/gu,"").toLowerCase();
      const expectsRecords = screen.id.startsWith("S-") && (
        /\b(nov[oa]|adicionar|criar|editar|cadastro|cadastrar|new|add|formulario)\b/.test(normalize(screen.titulo)) ||
        screen.colunas.length && screen.acoes.some(action=>
          /^(editar|edit|excluir|delete|remover|novo|new|add|cadastrar|adicionar|gravar)$/.test(normalize(action))));
      if (expectsRecords && !create && !handoff) throw new Error("Cadastro indicado no levantamento sem rota de gestão.");
      if (!create) continue;
      if (edit()?.textContent!=="Editar" || remove()?.textContent!=="Excluir" || form())
        throw new Error("O exemplo inicial deve abrir em consulta com Editar e Excluir.");
      if (!recordRow("demonstracao")?.querySelector("[data-iv-row-edit]"))
        throw new Error("Editar ausente na linha de demonstração.");
      await follow(create);
      await waitFor(()=>location.hash.includes("registro=novo") && form()?.dataset.registro==="novo","Abrir cadastro da prévia");
      fill(form(),1);
      await submitVisibleForm(form());
      await waitFor(()=>note("Registro da prévia salvo") && !location.hash.includes("registro=novo"),"Criar na prévia");
      const detail = location.hash;
      const selected = new URLSearchParams(detail.split("?")[1]).get("registro");
      if (!selected || selected==="demonstracao") throw new Error("O novo registro não recebeu um identificador próprio: "+detail);
      await go(base);
      const stored = document.querySelector('.tn-preview-records a[href="'+detail+'"]');
      if (!stored) throw new Error("O registro novo não aparece na lista.");
      await follow(stored);
      await waitFor(()=>location.hash===detail && readPath()===detail && edit() && remove() && !form(),"Consultar registro");
      await go(base);
      const observedTable = document.querySelector("[data-colunas-observadas]");
      const listRows = [...document.querySelectorAll(".tn-preview-records li")];
      const observedRows = [...observedTable?.querySelectorAll("tbody tr") || []].filter(row=>!row.querySelector("td[colspan]"));
      for (const row of [...listRows,...observedRows]) {
        const actions = row.querySelector(".tn-preview-row-actions");
        const editLink = actions?.querySelector("[data-iv-row-edit]");
        const deleteButton = actions?.querySelector("[data-action=iv-delete]");
        const params = new URLSearchParams(editLink?.getAttribute("href").split("?")[1]);
        if (editLink?.textContent!=="Editar" || !editLink.getClientRects().length ||
            deleteButton?.textContent!=="Excluir" || deleteButton.disabled || !deleteButton.getClientRects().length ||
            params.get("modo")!=="editar" || !actions.dataset.registro || params.get("registro")!==actions.dataset.registro ||
            deleteButton.dataset.registro!==actions.dataset.registro)
          throw new Error("Editar ou Excluir ausente ou associado a outro registro.");
      }
      const tableEdit = observedTable?.querySelector('.tn-preview-row-actions[data-registro="'+selected+'"] [data-iv-row-edit]');
      await follow(tableEdit || recordRow(selected).querySelector("[data-iv-row-edit]"));
      await waitFor(()=>location.hash.includes("modo=editar") && form()?.dataset.registro===selected,"Abrir edição do registro");
      fill(form(),2);
      const values = Array.from(form().elements).filter(input=>input.name && !input.disabled && !["file","password"].includes(input.type))
        .map(input=>[input.id,/checkbox|radio/.test(input.type)?input.checked:input.value]);
      await submitVisibleForm(form());
      await waitFor(()=>location.hash===detail && !form() && note("Registro da prévia salvo"),"Editar na prévia");
      await go(base);
      await go(detail);
      await waitFor(()=>readPath()===detail && edit(),"Reabrir dados do registro");
      await follow(edit());
      await waitFor(()=>location.hash.includes("modo=editar") && form()?.dataset.registro===selected,"Conferir os dados editados");
      const mismatch = values.filter(([id])=>id).find(([id,value])=>{
        const input = document.getElementById(id);
        return !input || (typeof value==="boolean"?input.checked:input.value)!==value;
      });
      if (mismatch) throw new Error("A edição não persistiu no campo "+mismatch[0]+".");
      await go(base);
      const otherRecord = readPath();
      if (!otherRecord || otherRecord===detail) throw new Error("Seleção inicial não aponta para o registro de demonstração.");
      await go(otherRecord);
      const targetRow = recordRow(selected);
      const targetName = targetRow.closest("li").querySelector(".tn-cell-link").textContent;
      targetRow.querySelector("[data-action=iv-delete]").click();
      await waitFor(()=>document.querySelector('dialog[open] [data-form="inventario-excluir"]')?.dataset.registro===selected &&
        document.querySelector("dialog[open] .tn-dialog-content p")?.textContent.includes(targetName),
      "Confirmação deve identificar o registro da linha");
      await submitVisibleForm(document.querySelector('[data-form="inventario-excluir"]'));
      await waitFor(()=>location.hash===otherRecord && !recordRow(selected) && note("Registro da prévia removido"),"Excluir na prévia e manter outra seleção");
      if (readPath()!==otherRecord || !recordRow("demonstracao")) throw new Error("O outro registro foi afetado pela exclusão.");
      result.crud++;
    } catch (error) {
      result.failures.push(system.id+"/"+screen.id+" · "+error.message);
    }
  }
  return result;
}

export async function auditPublicDetails() {
  const go = async hash => {
    if (location.hash!==hash) await new Promise(resolve=>{
      addEventListener("hashchange",resolve,{once:true});
      location.hash = hash;
    });
  };
  let records = 0, details = 0, retries = 0;
  for (const section of ["editais","atas","contratos","sessoes"]) {
    const paths = new Set();
    for (const query of ["","?p=2"]) {
      await go("#/"+section+query);
      for (const item of document.querySelectorAll('tbody a[href*="/detalhe/"]')) paths.add(item.getAttribute("href"));
    }
    if (paths.size!==12) throw new Error(section+" · "+paths.size+" resultados disponíveis para consulta");
    for (const path of paths) {
      await go(path);
      const retry = document.querySelector('a[href*="retentativa=1"]');
      if (retry) {await go(retry.getAttribute("href"));retries++;}
      const tabs = Array.from(document.querySelectorAll(".tn-tabs a"),tab=>tab.getAttribute("href"));
      if (tabs.length!==4) throw new Error(path+" · Abas de dados ausentes");
      for (const tab of tabs) {
        await go(tab);
        if (!document.querySelector(".tn-table tbody td")?.textContent.trim()) throw new Error(tab+" · Dados de exemplo ausentes");
        details++;
      }
      records++;
    }
  }
  return {records,details,retries};
}

export async function auditSeededPaths(expectedCrud) {
  async function go(hash) {
    if (location.hash===hash) return;
    await new Promise(resolve=>{
      addEventListener("hashchange",resolve,{once:true});
      location.hash = hash;
    });
  }
  const product = document.documentElement.dataset.produto;
  const domain = window.TonniDominios[product];
  const paths = Array.from(document.querySelectorAll(".tn-navigation a"),link=>link.getAttribute("href"));
  const audited = {pages:0,records:0,histories:0,extra:0,crudRecords:0,disabledActions:0};
  const checkedCrud = new Set();
  const labels = ["Editar","Excluir"];
  function managementIn(container, route) {
    const controls = [...container?.querySelectorAll("a, button") || []];
    return labels.map(label=>{
      const control = controls.find(item=>item.textContent.trim()===label);
      if (!control?.getClientRects().length) throw new Error(route+" · "+label+" ausente");
      const reasonId = control.getAttribute("aria-describedby");
      const reason = reasonId && document.getElementById(reasonId);
      if (control.disabled && (!reason?.textContent.trim() || !reason.getClientRects().length ||
        (container.matches(".tn-row-management") && !container.contains(reason))))
        throw new Error(route+" · "+label+" bloqueado sem motivo visível na posição correta");
      return {control,reason:reason?.textContent.trim() || ""};
    });
  }
  for (const path of paths) {
    await go(path);
    const part = path.slice(2);
    const page = domain.pages[part];
    if (!document.querySelector("main h1") || /Página indisponível|Armazenamento indisponível|Acesso restrito/.test(document.querySelector("main h1").textContent))
      throw new Error(path+" · Sem tela acessível");
    if (page?.columns || page?.notice || page?.report) {
      if (!document.querySelector(".tn-main .tn-table tbody tr td")?.textContent.trim()) throw new Error(path+" · Sem dados de exemplo");
    } else if (page?.stationMap && !document.querySelector(".tn-stations article")) throw new Error(path+" · Sem estação de exemplo");
    else if (page?.roomEntry && !document.querySelector("[data-form=vc-entrar]")) throw new Error(path+" · Sem pré-entrada");
    else if (page?.roomPreferences && !document.querySelector("[data-form=vc-preferencias]")) throw new Error(path+" · Sem dispositivos");
    else if (part==="guia" && !document.querySelector(".tn-guide li a")) throw new Error(path+" · Sem passo demonstrativo");
    audited.pages++;
    if (!page?.columns) continue;
    const hasCrud = expectedCrud.includes(part);
    const records = [];
    while (true) {
      const actionHeader = [...document.querySelectorAll(".tn-table thead th")].some(th=>th.textContent.trim()==="Ações");
      if (actionHeader!==hasCrud) throw new Error(path+" · Coluna Ações incompatível com o cadastro");
      for (const link of document.querySelectorAll('tbody a[href*="/detalhe/"]')) {
        const recordPath = link.getAttribute("href");
        const recordId = recordPath.split("?")[0].split("/").at(-1);
        const actions = link.closest("tr").querySelector(".tn-row-management");
        if (!hasCrud) {
          if (actions) throw new Error(recordPath+" · Ações de CRUD em uma linha de consulta ou operação");
          records.push({recordPath});
          continue;
        }
        const [edit,remove] = managementIn(actions,recordPath+" · linha");
        if (actions.dataset.registro!==recordId ||
            (!edit.control.disabled && edit.control.getAttribute("href")?.split("?")[0]!==path+"/editar/"+recordId) ||
            (!remove.control.disabled && remove.control.dataset.registro!==recordId))
          throw new Error(recordPath+" · A linha aponta para outro registro");
        records.push({recordPath,reasons:[edit.reason,remove.reason]});
      }
      const next = [...document.querySelectorAll(".tn-list-footer a")].find(link=>link.textContent==="Próxima");
      if (!next) break;
      await go(next.getAttribute("href"));
    }
    for (const {recordPath,reasons} of records) {
      await go(recordPath);
      if (!document.querySelector(".tn-detail-grid dd")?.textContent.trim()) throw new Error(recordPath+" · Detalhe sem dados");
      audited.records++;
      const controls = [...document.querySelectorAll(".tn-heading .tn-actions a, .tn-heading .tn-actions button")];
      const management = controls.filter(control=>["Editar","Excluir"].includes(control.textContent.trim()));
      if (hasCrud) {
        const detailActions = managementIn(document.querySelector(".tn-heading .tn-actions"),recordPath+" · detalhe");
        if (detailActions.some(({reason},index)=>reason!==reasons[index]))
          throw new Error(recordPath+" · A linha e o detalhe aplicam bloqueios diferentes");
        audited.disabledActions += detailActions.filter(({control})=>control.disabled).length;
        checkedCrud.add(part);
        audited.crudRecords++;
      } else if (management.length) throw new Error(recordPath+" · CRUD em uma rotina de consulta ou operação");
      const history = document.querySelector('.tn-tabs a[href*="aba=historico"]')?.getAttribute("href");
      if (!history) throw new Error(recordPath+" · Histórico ausente");
      await go(history);
      if (!document.querySelector(".tn-table tbody td")?.textContent.trim()) throw new Error(history+" · Histórico sem dados");
      audited.histories++;
    }
  }
  const missed = expectedCrud.filter(part=>!checkedCrud.has(part));
  if (missed.length) throw new Error("Cadastros sem registro demonstrativo verificado · "+missed.join(", "));
  if (product==="videoconferencia") {
    await go("#/sala/ex-reuniao-planejamento");
    const selectors = {participantes:".tn-person-row",chat:".tn-person-row",quadro:".tn-board-note",salas:".tn-person-row"};
    const panels = Array.from(document.querySelectorAll('a[href*="painel="]'),link=>link.getAttribute("href"));
    if (panels.length!==4) throw new Error("Sala de demonstração · Painéis ausentes.");
    for (const path of panels) {
      await go(path);
      const panel = new URLSearchParams(path.split("?")[1]).get("painel");
      if (!document.querySelector(".tn-call-side "+selectors[panel])?.textContent.trim()) throw new Error(path+" · Sala sem exemplo");
      audited.extra++;
    }
  }
  return audited;
}
