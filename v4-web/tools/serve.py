"""Optional loopback preview for machines with Python but no Node.js."""
from http.server import ThreadingHTTPServer, SimpleHTTPRequestHandler
from pathlib import Path
from urllib.parse import urlsplit, unquote
import webbrowser

base = Path(__file__).resolve().parents[1]
root = (base / "dist").resolve()
csp = next(line.split(": ", 1)[1] for line in (base / "deploy/headers.txt").read_text().splitlines()
           if "Content-Security-Policy:" in line)

class Preview(SimpleHTTPRequestHandler):
    def translate_path(self, url):
        path = unquote(urlsplit(url).path)
        p = (root / ("index.html" if path == "/" else path.lstrip("/"))).resolve()
        return str(p if root in p.parents and p.is_file() else root / "404.missing")

    def guess_type(self, name):
        return {".wasm": "application/wasm", ".js": "text/javascript", ".webmanifest": "application/manifest+json",
                ".svg": "image/svg+xml"}.get(Path(name).suffix, super().guess_type(name))

    def end_headers(self):
        self.send_header("Cache-Control", "no-cache")
        self.send_header("Content-Security-Policy", csp)
        self.send_header("X-Content-Type-Options", "nosniff")
        super().end_headers()

if __name__ == "__main__":
    with ThreadingHTTPServer(("127.0.0.1", 48633), Preview) as server:
        url = "http://127.0.0.1:48633/"
        print("PaperDesk Web", url, "Ctrl+C to stop")
        webbrowser.open(url)
        server.serve_forever()
