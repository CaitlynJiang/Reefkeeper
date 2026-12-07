import ctypes
import functools
import http.server
import os
from pathlib import Path
import subprocess
import time


def send_clicks(output, read_button, sleep=time.sleep):
    previous = read_button()
    heartbeat = time.monotonic()
    output.write(b"event: ready\ndata: 1\n\n")
    output.flush()
    while True:
        current = read_button()
        if current and not previous:
            output.write(b"event: capture\ndata: 1\n\n")
            output.flush()
        elif time.monotonic() - heartbeat > 2:
            output.write(b": heartbeat\n\n")
            output.flush()
            heartbeat = time.monotonic()
        previous = current
        sleep(0.008)


class CaptureHandler(http.server.SimpleHTTPRequestHandler):
    def do_GET(self):
        if self.path != "/clicks":
            return super().do_GET()
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        try:
            send_clicks(self.wfile, lambda: bool(ctypes.windll.user32.GetAsyncKeyState(4) & 0x8000))
        except ConnectionError:
            pass


def main():
    handler = functools.partial(CaptureHandler, directory=str(Path(__file__).parent))
    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler) as server:
        url = f"http://127.0.0.1:{server.server_port}/"
        for location in ("PROGRAMFILES", "PROGRAMFILES(X86)", "LOCALAPPDATA"):
            edge = Path(os.environ.get(location, "")) / "Microsoft/Edge/Application/msedge.exe"
            if edge.is_file():
                subprocess.Popen([str(edge), url])
                break
        else:
            raise SystemExit("Microsoft Edge executable not found.")
        print("Open in Edge:", url, flush=True)
        server.serve_forever()


if __name__ == "__main__":
    main()
