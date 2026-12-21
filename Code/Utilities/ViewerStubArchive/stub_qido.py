"""A stand-in DICOMweb archive for proving the viewer proxy without a PACS.

Returns one study for a QIDO-RS search and echoes the query string it received, so the proxy's
parameter allowlist and limit clamp are observable from the caller's side rather than inferred.

Not part of the product. It exists because the real archive is not installed yet (Phase 2 deployment
facts are still open), and the proxy's request shape is worth proving before then.

    python stub_qido.py 8099
"""

import json
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer


STUDY = {
    "0020000D": {"vr": "UI", "Value": ["1.2.826.0.1.3680043.10.5432.1"]},
    "00080050": {"vr": "SH", "Value": ["RAD-00000003"]},
    "00100020": {"vr": "LO", "Value": ["2505000001"]},
    "00100010": {"vr": "PN", "Value": [{"Alphabetic": "^Test"}]},
    "00080061": {"vr": "CS", "Value": ["CT"]},
}


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):  # noqa: N802 - BaseHTTPRequestHandler's contract
        if self.path.startswith("/rs/studies"):
            body = json.dumps([STUDY]).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "application/dicom+json")
            self.send_header("X-Stub-Query", self.path.split("?", 1)[1] if "?" in self.path else "")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return

        self.send_response(404)
        self.send_header("Content-Type", "application/dicom+json")
        self.end_headers()
        self.wfile.write(b'{"error":"not found"}')

    def log_message(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (self.command, self.path))


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8099
    HTTPServer(("127.0.0.1", port), Handler).serve_forever()
