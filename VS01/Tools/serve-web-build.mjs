import { createReadStream } from "node:fs";
import { stat } from "node:fs/promises";
import { createServer } from "node:http";
import { dirname, extname, isAbsolute, relative, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

const defaultBuild = resolve(dirname(fileURLToPath(import.meta.url)), "../Builds/0.5.0/WebGL");
const root = resolve(process.argv[2] ?? defaultBuild);
const port = Number(process.argv[3] ?? 8000);
if (!(await stat(resolve(root, "index.html"))).isFile()) throw new Error("Missing WebGL index.html");

const mime = {
    ".html": "text/html; charset=utf-8",
    ".js": "application/javascript",
    ".wasm": "application/wasm",
    ".css": "text/css",
    ".png": "image/png",
    ".svg": "image/svg+xml",
    ".ico": "image/x-icon",
    ".json": "application/json",
};

const server = createServer(async (request, response) => {
    if (request.method !== "GET" && request.method !== "HEAD") {
        response.writeHead(405, { Allow: "GET, HEAD" }).end();
        return;
    }
    try {
        const pathname = decodeURIComponent(new URL(request.url, "http://localhost").pathname);
        const file = resolve(root, "." + (pathname === "/" ? "/index.html" : pathname));
        const fromRoot = relative(root, file);
        if (isAbsolute(fromRoot) || fromRoot === ".." || fromRoot.startsWith(".." + sep)) {
            response.writeHead(403).end();
            return;
        }
        const info = await stat(file);
        if (!info.isFile()) {
            response.writeHead(404).end();
            return;
        }
        const compressed = /\.(br|gz)$/.exec(file);
        const format = extname(compressed ? file.slice(0, -compressed[0].length) : file);
        const headers = {
            "Content-Type": mime[format] ?? "application/octet-stream",
            "Content-Length": info.size,
        };
        if (compressed) headers["Content-Encoding"] = compressed[1] === "br" ? "br" : "gzip";
        response.writeHead(200, headers);
        if (request.method === "HEAD") response.end();
        else createReadStream(file).on("error", () => response.destroy()).pipe(response);
    } catch (error) {
        response.writeHead(error.code === "ENOENT" ? 404 : 400).end();
    }
});
server.listen(port, "127.0.0.1", () => console.log(`http://127.0.0.1:${server.address().port}/`));
