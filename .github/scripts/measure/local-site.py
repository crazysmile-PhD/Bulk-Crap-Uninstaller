# A reproducible loopback-only workload. No file is ever placed in a browser cache.
from http.server import ThreadingHTTPServer,BaseHTTPRequestHandler
import json,struct,math,wave,io,pathlib,sys,urllib.parse
root=pathlib.Path(sys.argv[1])
class Site(BaseHTTPRequestHandler):
    def do_GET(self):
        url=urllib.parse.urlparse(self.path)
        parts=url.path.strip('/').split('/')
        media='text/html'
        body=b''
        if parts[0]=='s' and parts[1].isdigit():
            body=b"""<!doctype html><title>Training library</title>
            <h1>Training library</h1><p id="status"></p>
            <script>
            async function browse(){
              let n=Number(location.pathname.split('/')[2]), total=0;
              for (let i=0;i<24;i++){
                const id=n*24+i;
                const r=await fetch('/audio/'+id+'.wav');
                const data=await r.arrayBuffer();
                if (!r.ok || data.byteLength!==441044) return;
                total+=data.byteLength;
                document.querySelector('#status').textContent='Loaded '+(i+1)+' audio previews';
              }
              await fetch('/complete/'+n+'?bytes='+total);
            }
            browse()</script>"""
        elif parts[0]=='audio' and parts[1].split('.')[0].isdigit():
            key=int(parts[1].split('.')[0])
            stream=io.BytesIO()
            with wave.open(stream,'wb') as f:
                f.setparams((1,2,44100,0,'NONE','not compressed'))
                rate=math.pi*2*(220+key*3)/44100
                sample=struct.pack('<44100h',*(round(math.sin(rate*i)*2400) for i in range(44100)))
                f.writeframes(sample*5)
            media='audio/wav'
            body=stream.getvalue()
        elif parts[0]=='complete' and parts[1].isdigit():
            n=int(parts[1])
            size=int(urllib.parse.parse_qs(url.query)['bytes'][0])
            if size==24*441044:
                (root/f'done-{n}').write_text(str(size))
        self.send_response(200)
        self.send_header('Content-Type',media)
        self.send_header('Cache-Control','public, max-age=2592000' if media=='audio/wav' else 'no-store')
        self.send_header('Content-Length',str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self,format,*args): pass
server=ThreadingHTTPServer(('127.0.0.1',0),Site)
(root/'port').write_text(str(server.server_port))
server.serve_forever()
