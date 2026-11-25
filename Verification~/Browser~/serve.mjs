import {createServer} from "node:http";
import {createReadStream} from "node:fs";
import {stat} from "node:fs/promises";
import path from "node:path";

export async function servePlayer(project) {
    const root = path.join(project, "Players", "Web");
    const types = {".html":"text/html", ".js":"application/javascript", ".wasm":"application/wasm", ".data":"application/octet-stream", ".css":"text/css"};
    const server = createServer(async (request,response) => {
        const pathname = new URL(request.url,"http://127.0.0.1").pathname.replace(/\/$/,"/index.html");
        const file = path.resolve(root,"." + pathname);
        if (!file.startsWith(root + path.sep)) { response.writeHead(403).end(); return; }
        try {
            const info = await stat(file);
            response.writeHead(200,{"Content-Type":types[path.extname(file)] || "application/octet-stream","Content-Length":info.size});
            createReadStream(file).on("error",()=>response.destroy()).pipe(response);
        } catch { response.writeHead(404).end(); }
    });
    await new Promise(done=>server.listen(0,"127.0.0.1",done));
    return server;
}
