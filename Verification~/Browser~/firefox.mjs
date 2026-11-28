import {spawn} from "node:child_process";
import {createServer} from "node:net";
import {mkdtemp,writeFile} from "node:fs/promises";
import path from "node:path";
import {setTimeout as delay} from "node:timers/promises";
import {servePlayer} from "./serve.mjs";

const project = path.resolve(process.argv[2]);
const marker = process.argv[3] || "SHADER_GALLERY";
const server = await servePlayer(project);
const profile = await mkdtemp(path.join(project,"firefox-"));
const reservation=createServer();
await new Promise(done=>reservation.listen(0,"127.0.0.1",done));
const port=reservation.address().port;
await new Promise(done=>reservation.close(done));
const firefox=spawn(process.env.FIREFOX_PATH || "C:\\Program Files\\Mozilla Firefox\\firefox.exe",
    ["--headless","--no-remote","--profile",profile,"--remote-debugging-port",String(port),"about:blank"],
    {windowsHide:true,stdio:"ignore"});
let ws;
try {
    for (let attempt=0;attempt<100 && !ws;attempt++) {
        const candidate=new WebSocket("ws://127.0.0.1:"+port+"/session");
        const ready=await new Promise(done=>{ candidate.onopen=()=>done(true); candidate.onerror=()=>done(false); });
        if(ready) ws=candidate;
        else await delay(200);
    }
    if(!ws) throw Error("Firefox did not open a BiDi session.");
    let serial=0;
    const waiting=new Map(), messages=[];
    ws.onmessage=({data})=>{
        const packet=JSON.parse(data);
        if (packet.id) { waiting.get(packet.id)?.(packet); waiting.delete(packet.id); }
        if (packet.method==="log.entryAdded") messages.push(packet.params.text || "");
    };
    const command=(method,params={})=>new Promise((resolve,reject)=>{
        const id=++serial;
        waiting.set(id,p=>p.type==="error"?reject(Error(p.message)):resolve(p.result));
        ws.send(JSON.stringify({id,method,params}));
    });
    const session=await command("session.new",{capabilities:{alwaysMatch:{}}});
    messages.push("Firefox "+session.capabilities.browserVersion);
    await command("session.subscribe",{events:["log.entryAdded"]});
    const {contexts}=await command("browsingContext.getTree",{});
    const context=contexts[0].context;
    await command("browsingContext.navigate",{context,url:"http://127.0.0.1:"+server.address().port,wait:"none"});
    for(let i=0;i<240 && !messages.some(m=>m.includes(marker+" "));i++) await delay(500);
    if (marker==="COLOR_CARDS") await delay(1000);
    const info=await command("script.evaluate",{target:{context},awaitPromise:false,expression:
        "(() => {const gl=document.querySelector('canvas')?.getContext('webgl2');return gl ? gl.getParameter(gl.VERSION)+' / '+gl.getParameter(gl.RENDERER) : 'No WebGL 2 context';})()"});
    messages.push("Browser GPU "+info.result?.value);
    await writeFile(path.join(project,"firefox.log"),messages.join("\n"));
    const capture=await command("browsingContext.captureScreenshot",{context});
    await writeFile(path.join(project,"firefox.png"),Buffer.from(capture.data,"base64"));
    console.log(messages.filter(m=>m.includes(marker+" ")||m.startsWith("Browser GPU")||m.startsWith("Firefox ")).join("\n"));
    if(!messages.some(m=>m.includes(marker+" PASS OpenGLES3"))) throw Error("Firefox player probe failed.");
} finally {
    ws?.close();
    firefox.kill();
    server.close();
}
