"use strict";

const orderFilters=document.querySelector("[data-os-filters]");
if(orderFilters){
    const control=name=>orderFilters.elements.namedItem(name);
    control("area").addEventListener("change",()=>{
        control("tipo").value="";
        control("situacao").value="";
    });
    const refresh=document.querySelector("[data-os-timer]");
    const setting="tonni.orders.auto";
    refresh.checked=sessionStorage.getItem(setting)==="true";
    refresh.onchange=()=>sessionStorage.setItem(setting,String(refresh.checked));
    let changed=false;
    orderFilters.oninput=()=>{changed=true;};
    setInterval(()=>{
        if(refresh.checked && !changed && !document.hidden && !orderFilters.contains(document.activeElement))
            location.reload();
    },60000);
    document.querySelector("[data-os-refresh]").onclick=()=>orderFilters.requestSubmit();
    document.querySelector("[data-os-period]").onchange=event=>{
        const option=event.target.value;
        if(!option)return;
        const from=new Date(),to=new Date();
        if(option==="week")from.setDate(from.getDate()-(from.getDay()+6)%7);
        if(option==="month")from.setDate(1);
        if(option==="quarter")from.setMonth(from.getMonth()-2,1);
        if(option==="year")from.setMonth(0,1);
        if(option==="yesterday"){from.setDate(from.getDate()-1);to.setTime(from.getTime());}
        control("inicio").valueAsNumber=Date.UTC(from.getFullYear(),from.getMonth(),from.getDate());
        control("fim").valueAsNumber=Date.UTC(to.getFullYear(),to.getMonth(),to.getDate());
        orderFilters.requestSubmit();
    };
    const panel=document.querySelector("[data-os-metrics]");
    document.querySelector("[data-os-hide]").onclick=event=>{
        panel.hidden=!panel.hidden;
        event.target.textContent=panel.hidden?"Exibir indicadores":"Ocultar indicadores";
    };
    for(const item of panel.querySelectorAll("[data-os-indicator]")) {
        const value=item.querySelector("strong");
        const amount=value.textContent;
        item.title="Ocultar ou exibir o valor";
        item.onclick=()=>{
            const hide=item.getAttribute("aria-pressed")!=="true";
            item.setAttribute("aria-pressed",String(hide));
            value.textContent=hide?"••••":amount;
        };
    }
}

const orderVehicle=document.querySelector('[name="f.veiculo"]');
const orderPlate=document.querySelector('[name="f.placa"]');
if(orderVehicle && orderPlate) {
    const syncVehicle=()=>{
        orderPlate.disabled=!!orderVehicle.value;
        if(orderPlate.disabled) orderPlate.value="";
        orderPlate.placeholder=orderPlate.disabled?"Vinculada à frota":"";
    };
    orderVehicle.addEventListener("change",syncVehicle);
    syncVehicle();
}

for(const key of ["origem","destino","motivo"]){
    const source=document.querySelector('[name="f.'+key+'Id"]');
    const target=document.querySelector('[name="f.'+key+'"]');
    if(!source || !target) continue;
    source.addEventListener("change",()=>{
        if(source.value)target.value=source.selectedOptions[0].textContent;
        target.readOnly=!!source.value;
    });
    target.readOnly=!!source.value;
}
