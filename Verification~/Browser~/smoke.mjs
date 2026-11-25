import {spawn} from "node:child_process";
import {readFile,writeFile,mkdtemp} from "node:fs/promises";
import {servePlayer} from "./serve.mjs";
import path from "node:path";
import {setTimeout as delay} from "node:timers/promises";

const project = path.resolve(process.argv[2]);
const marker = process.argv[3] || "COLOR_CARDS";
const expected = process.argv[4] || "PASS";
const frames = process.argv.includes("--frames");
const server = await servePlayer(project);
const profile = await mkdtemp(path.join(project,"browser-"));
const angle = process.env.WEB_SHADER_ANGLE || "swiftshader";
const chrome = spawn(process.env.CHROME_PATH || "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
    ["--headless=new","--enable-gpu","--use-angle="+angle,...(angle === "swiftshader" ? ["--enable-unsafe-swiftshader"] : []),"--remote-debugging-port=0","--no-first-run",
     "--no-default-browser-check","--window-size=1000,700","--user-data-dir="+profile,"about:blank"],{windowsHide:true,stdio:"ignore"});
let ws;
try {
    let port;
    for (let i=0; i<100 && !port; i++) {
        try {port = (await readFile(path.join(profile,"DevToolsActivePort"),"utf8")).split("\n")[0];} catch {await delay(200);}
    }
    const tabs = await (await fetch("http://127.0.0.1:"+port+"/json/list")).json();
    ws = new WebSocket(tabs.find(t => t.type==="page").webSocketDebuggerUrl);
    await new Promise((ok,fail) => {ws.onopen=ok; ws.onerror=fail;});
    let serial = 0;
    const pending = new Map(), messages = [];
    ws.onmessage = ({data}) => {
        const packet = JSON.parse(data);
        if (packet.id) {pending.get(packet.id)?.(packet); pending.delete(packet.id);}
        if (packet.method==="Runtime.consoleAPICalled") messages.push(packet.params.args.map(a=>a.value ?? a.description).join(" "));
        if (packet.method==="Runtime.exceptionThrown") messages.push(packet.params.exceptionDetails.exception?.description || "Exception");
    };
    const command = async(method,params={})=>new Promise((ok,fail)=>{
        const id = ++serial;
        pending.set(id,p=>p.error?fail(Error(p.error.message)):ok(p.result));
        ws.send(JSON.stringify({id,method,params}));
    });
    await command("Runtime.enable");
    await command("Page.enable");
    await command("Page.navigate",{url:"http://127.0.0.1:"+server.address().port+(frames?"/?capture=1":"/")});
    for (let i=0; i<240 && !messages.some(m=>m.includes(marker + " ")); i++) await delay(500);
    await delay(1000);
    const info = await command("Runtime.evaluate",{expression:
        `(() => { const gl = document.querySelector("canvas")?.getContext("webgl2"); if (!gl) return "Missing WebGL 2 context";
        const ext = gl.getExtension("WEBGL_debug_renderer_info"); return gl.getParameter(gl.VERSION) + " / " +
        (ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER)); })()`,returnByValue:true});
    messages.push("Browser GPU " + info.result.value);
    const captures=new Map();
    for (let i=0;i<messages.length;i++) {
        const frame=/^FIELD_FRAME (\d+) (\d+) (\d+) ([A-Za-z0-9+/=]+)/.exec(messages[i]);
        if (!frame) continue;
        const [,id,offset,total,data]=frame;
        const previous=captures.get(id) || "";
        if (previous.length!==Number(offset)) throw Error("Missing frame data for "+id);
        const image=previous+data;
        captures.set(id,image);
        if (image.length===Number(total)) {
            const png=Buffer.from(image,"base64");
            if (png.toString("ascii",png.length-8,png.length-4)!=="IEND") throw Error("Incomplete PNG for "+id);
            await writeFile(path.join(project,"frame-"+id+".png"),png);
            captures.delete(id);
        }
        messages[i]="Field frame "+id+" at "+offset;
    }
    if (captures.size) throw Error("Incomplete field frames.");
    await writeFile(path.join(project,"browser.log"),messages.join("\n"));
    const screen = await command("Page.captureScreenshot",{format:"png"});
    await writeFile(path.join(project,"browser.png"),Buffer.from(screen.data,"base64"));
    console.log(messages.filter(m=>m.includes(marker + " ")||m.includes("WebGL 2")||m.startsWith("PAIR ")||m.startsWith("CONTROL ")).join("\n"));
    if (!messages.some(m=>m.includes(marker + " " + expected + " OpenGLES3"))) throw Error("WebGL player probe failed.");
} finally {
    ws?.close();
    chrome.kill();
    server.close();
}
