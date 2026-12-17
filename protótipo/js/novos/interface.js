"use strict";

(() => {
  const escape = value => String(value ?? "").replace(/[&<>"']/g, character => ({
    "&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;",
  })[character]);
  const normalize = value => String(value ?? "").normalize("NFD").replace(/\p{Diacritic}/gu,"").toLowerCase();
  const selectOptions = (values, selected, empty) =>
    (empty === undefined ? "" : '<option value="">'+escape(empty)+'</option>')+
    values.map(entry => {
      const [value,label] = Array.isArray(entry) ? entry : [entry,entry];
      const active = Array.isArray(selected) ? selected.includes(value) : String(value)===String(selected ?? "");
      return '<option value="'+escape(value)+'"'+(active?" selected":"")+'>'+escape(label)+'</option>';
    }).join("");
  const route = (path, query) => "#/"+path+(query && String(query) ? "?"+String(query) : "");
  const link = (href,text,classes = "", attrs = "") =>
    '<a class="'+classes+'" href="'+escape(href)+'" '+attrs+'>'+escape(text)+'</a>';
  const button = (action,text,classes = "button secondary", attrs = "") =>
    '<button type="button" class="'+classes+'" data-action="'+escape(action)+'" '+attrs+'>'+escape(text)+'</button>';
  const title = (name,description = "",actions = "") =>
    '<header class="tn-heading"><div><h1>'+escape(name)+'</h1>'+
    (description ? '<p>'+escape(description)+'</p>' : "")+'</div>'+ (actions ? '<div class="tn-actions">'+actions+'</div>' : "")+'</header>';
  const empty = (name,description = "",actions = "") =>
    '<div class="tn-empty"><h2>'+escape(name)+'</h2>'+(description ? '<p>'+escape(description)+'</p>' : "")+actions+'</div>';
  const badge = name => '<span class="tn-badge '+(
    /encerrad|entregue|alocad|dispon[ií]vel|conclu[ií]d|recebid|escriturad/i.test(name) && !/indispon/i.test(name) ? "tn-good" :
    /manuten|penden|aguard|pausa|indispon|restrit/i.test(name) ? "tn-wait" : "")+'">'+escape(name)+'</span>';
  const panel = (content, heading = "", extra = "") =>
    '<section class="tn-panel '+extra+'">'+(heading?'<h2>'+escape(heading)+'</h2>':"")+content+'</section>';

  function dataTable(headers, rows, caption = "", emptyRow = "") {
    if (!rows.length && !emptyRow) return empty("Nenhum registro encontrado","Altere os filtros ou crie um registro quando a operação permitir.");
    const data = rows.length ? rows.map(row=>'<tr>'+row.map((cell,index)=>'<td data-column="'+escape(headers[index])+'">'+cell+'</td>').join("")+'</tr>').join("") :
      '<tr><td colspan="'+headers.length+'">'+escape(emptyRow)+'</td></tr>';
    return '<div class="tn-table-wrap" role="region" aria-label="'+escape(caption || "Tabela de resultados")+'" tabindex="0"><table class="tn-table">'+
      '<thead><tr>'+headers.map(header=>'<th scope="col">'+escape(header)+'</th>').join("")+'</tr></thead><tbody>'+
      data+'</tbody></table></div>';
  }

  function fieldControl(field, value, scenario = {}) {
    const {id,label,type} = field;
    const group = field.hideIf ? ' data-hide-if="'+escape(field.hideIf)+'"' : field.showIf ? ' data-show-if="'+escape(field.showIf)+'"' : "";
    const attrs = ' id="tn-'+escape(id)+'" name="'+escape(field.radioGroup || id)+'"'+
      (field.required?' required data-required="1"':"")+
      (field.disabled?' disabled':"")+
      (field.min==null?"":' min="'+escape(field.min)+'"')+
      (field.max==null?"":' max="'+escape(field.max)+'"')+
      (field.step==null?"":' step="'+escape(field.step)+'"')+
      (field.maxLength==null?"":' maxlength="'+escape(field.maxLength)+'"')+
      (field.pattern?' pattern="'+escape(field.pattern)+'"':"")+
      (field.placeholder?' placeholder="'+escape(field.placeholder)+'"':"");
    const wide = /textarea|file/.test(type) ? " tn-field-wide" : "";
    if (type === "checkbox" || type === "radio") {
      return '<label class="tn-check"'+group+'><input type="'+type+'"'+attrs+(value?' checked':"")+
        (type==="radio"?' value="'+escape(id)+'"':"")+'><span>'+escape(label)+(field.required?' <span aria-hidden="true">*</span>':"")+'</span></label>';
    }
    let control;
    if (type==="select" || type==="reference" || type==="multiple") {
      let values = field.values || [];
      if (type==="reference") values = (scenario.records?.(field.source) || []).filter(item=> !field.states || field.states.includes(item.status))
        .map(item=>[item.id,[item.nome,item.status, item.tarifa && scenario.format?.("tarifa",item.tarifa)].filter(Boolean).join(" · ")]);
      control = '<select'+attrs+(type==="multiple"?' multiple':"")+
        (field.depends?' data-reference="'+escape(field.source)+'" data-depends="'+escape(field.depends)+'"':"")+'>'+
        selectOptions(values,value,type==="multiple"?undefined:"Selecione")+'</select>';
    } else if (type==="textarea") control = '<textarea'+attrs+' rows="3">'+escape(value)+'</textarea>';
    else if (type==="output") control = '<output id="tn-'+escape(id)+'">'+escape(value ?? "—")+'</output>';
    else control = '<input type="'+escape(type)+'"'+attrs+(type==="file"?"":' value="'+escape(value ?? "")+'"')+'>';
    return '<label class="tn-field'+wide+'" for="tn-'+escape(id)+'"'+group+'><span>'+escape(label)+
      (field.required?' <span class="tn-required" aria-hidden="true">*</span>':"")+'</span>'+control+
      (field.help?'<small>'+escape(field.help)+'</small>':"")+'</label>';
  }

  function formFields(fields, defaults, scenario) {
    return '<div class="tn-form-grid">'+fields.map(field=>fieldControl(field,defaults?.[field.id] ?? field.value,scenario)).join("")+'</div>';
  }

  function form(type, fields, defaults = {}, scenario = {}, submit = "Salvar", footer = "", data = "") {
    return '<form class="tn-form" data-form="'+escape(type)+'" '+data+'>'+
      formFields(fields,defaults,scenario)+'<p class="tn-form-error" role="alert" hidden></p>'+
      '<footer class="tn-form-footer">'+footer+'<button type="submit" class="button primary">'+escape(submit)+'</button></footer></form>';
  }

  function formValues(formElement, fields) {
    const values = {};
    for (const field of fields) {
      const input = field.radioGroup ? formElement.querySelector("#tn-"+field.id) : formElement.elements.namedItem(field.id);
      if (!input || input.disabled || field.type==="password" && !input.value) continue;
      if (field.type==="checkbox" || field.type==="radio") values[field.id] = input.checked;
      else if (field.type==="file") {
        if (input.files[0]) values[field.id] = {name:input.files[0].name,blob:input.files[0]};
      } else if (field.type==="multiple") values[field.id] = Array.from(input.selectedOptions, option=>option.value);
      else if (input.value !== "") {
        const value = input.value.trim();
        if (!value && field.required) throw new Error("Preencha o campo "+field.label+".");
        values[field.id] = field.type==="number" || field.type==="range" ? Number(input.value) : value;
      }
    }
    return values;
  }

  function formError(formElement, message) {
    const element = formElement.querySelector(".tn-form-error");
    if (!element) return;
    element.hidden = !message;
    element.textContent = message;
    if (message) {
      element.tabIndex = -1;
      element.focus();
    }
  }

  function download(name, data, type = "text/plain;charset=utf-8") {
    const blob = data instanceof Blob ? data : new Blob([data],{type});
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = name;
    anchor.click();
    setTimeout(()=>URL.revokeObjectURL(url),60000);
  }

  function csv(headers, rows) {
    const clean = cell => {
      const value = String(cell ?? "");
      const safe = /^[=+@-]/.test(value) && !/^-?\d+([.,]\d+)?$/.test(value) ? "'"+value : value;
      return '"'+safe.replaceAll('"','""')+'"';
    };
    return "\ufeff"+[headers,...rows].map(row=>row.map(clean).join(";")).join("\r\n");
  }

  window.TonniUI = {escape,normalize,selectOptions,route,link,button,title,empty,badge,panel,dataTable,fieldControl,formFields,form,formValues,formError,download,csv};
})();
