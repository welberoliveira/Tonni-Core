import { createHash } from "node:crypto";
import { writeFile } from "node:fs/promises";
import { join } from "node:path";

export async function collectOpticalQr(js, selector, reference, kind) {
    if (!process.env.TONNI_BROWSER_OUTPUT) return;
    const name = kind === "pix" ? "pix-qr" : "oticas-qr";
    const qr=await js(`(()=>{
        const image=document.querySelector(${JSON.stringify(selector)});
        const canvas=document.createElement('canvas');
        canvas.width=canvas.height=480;
        const ctx=canvas.getContext('2d');
        ctx.fillStyle='white';ctx.fillRect(0,0,480,480);
        ctx.drawImage(image,0,0,480,480);
        const rgba=ctx.getImageData(0,0,480,480).data;
        let binary='';
        for(let i=0;i<rgba.length;i+=4)binary+=String.fromCharCode(rgba[i]);
        return btoa(binary);
    })()`);
    await writeFile(join(process.env.TONNI_BROWSER_OUTPUT, name + ".gray"), Buffer.from(qr, "base64"));
    await writeFile(join(process.env.TONNI_BROWSER_OUTPUT, name + ".sha256"), createHash("sha256").update(reference).digest("hex"));
}
