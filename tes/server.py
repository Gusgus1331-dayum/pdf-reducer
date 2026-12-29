# Pura-pura jadi github.com di mesin tes, supaya proses update bisa diuji tanpa rilis sungguhan.
import http.server, os, ssl, sys
folder = sys.argv[1]
class H(http.server.BaseHTTPRequestHandler):
    def reply(self):
        exe = os.path.join(folder, 'rilis.exe')
        if self.path.endswith('/releases/latest'):
            self.send_response(302)
            self.send_header('Location', self.path_root() + '/releases/tag/v9.9.9')
            self.send_header('Content-Length', '0'); self.end_headers()
        elif self.path.endswith('/releases/download/v9.9.9/PDF-Reducer.exe') and os.path.exists(exe):
            data = open(exe, 'rb').read()
            self.send_response(200); self.send_header('Content-Length', str(len(data))); self.end_headers()
            if self.command == 'GET': self.wfile.write(data)
        else:
            self.send_response(404); self.send_header('Content-Length', '0'); self.end_headers()
    def path_root(self): return 'https://github.com' + self.path[:-len('/releases/latest')]
    do_GET = do_HEAD = reply
    def log_message(self, *a): pass
s = http.server.ThreadingHTTPServer(('127.0.0.1', 443), H)
c = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); c.load_cert_chain(os.path.join(folder, 'cert.pem'))
s.socket = c.wrap_socket(s.socket, server_side=True)
s.serve_forever()
