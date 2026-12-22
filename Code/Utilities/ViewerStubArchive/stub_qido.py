"""A stand-in DICOMweb archive for proving the viewer proxy without a PACS.

Answers the reads the viewer page makes — study search, study metadata, series, instances, and a
rendered frame — so the proxy's routing, its parameter allowlist and its limit clamp are observable from
the caller's side rather than inferred. The study search echoes the query string it received in
``X-Stub-Query``, which is how "the gateway dropped an unlisted parameter" becomes visible.

The rendered frame is generated here (a small PNG written by this file, no imaging library) because the
point of the exercise is that a pixel travelled from an archive through the proxy into a page. Its pattern
encodes the instance number, so two different frames look different and a viewer showing the wrong one is
detectable by eye.

Not part of the product. It exists because the real archive is not installed yet (Phase 2 deployment
facts are still open), and the proxy's request shape is worth proving before then.

    python stub_qido.py 8099
"""

import json
import struct
import sys
import zlib
from http.server import BaseHTTPRequestHandler, HTTPServer

STUDY_UID = "1.2.826.0.1.3680043.10.5432.1"
SERIES = [
    ("1.2.826.0.1.3680043.10.5432.1.1", "CT", "AXIAL 5MM", 3),
    ("1.2.826.0.1.3680043.10.5432.1.2", "CT", "SCOUT", 1),
]

STUDY = {
    "0020000D": {"vr": "UI", "Value": [STUDY_UID]},
    "00080050": {"vr": "SH", "Value": ["RAD-00000003"]},
    "00080020": {"vr": "DA", "Value": ["20261222"]},
    "00100020": {"vr": "LO", "Value": ["2505000001"]},
    "00100010": {"vr": "PN", "Value": [{"Alphabetic": "^Test"}]},
    "00080061": {"vr": "CS", "Value": ["CT"]},
    "00081030": {"vr": "LO", "Value": ["CT SCAN"]},
}


def _png(width, height, pixel):
    """Encodes an RGB PNG. Written by hand so the stub needs nothing installed."""
    raw = bytearray()
    for y in range(height):
        raw.append(0)  # filter type 0 for this scanline
        for x in range(width):
            raw.extend(pixel(x, y))

    def chunk(kind, payload):
        return (
            struct.pack(">I", len(payload))
            + kind
            + payload
            + struct.pack(">I", zlib.crc32(kind + payload) & 0xFFFFFFFF)
        )

    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(bytes(raw), 9))
        + chunk(b"IEND", b"")
    )


def rendered_frame(instance_number):
    """A gradient whose bands move with the instance number, so frames are distinguishable."""
    width = height = 240
    offset = (instance_number * 37) % 256

    def pixel(x, y):
        ring = ((x - width // 2) ** 2 + (y - height // 2) ** 2) ** 0.5
        band = int(ring + offset) % 96
        return (
            40 + band * 2,
            60 + (band * 3) % 160,
            120 + (band * 2) % 120,
        )

    return _png(width, height, pixel)


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):  # noqa: N802 - BaseHTTPRequestHandler's contract
        path, _, query = self.path.partition("?")
        parts = [segment for segment in path.split("/") if segment]

        # /rs/studies[?query]
        if parts == ["rs", "studies"]:
            self._json([STUDY], extra_headers={"X-Stub-Query": query})
            return

        # /rs/studies/{study}/metadata
        if len(parts) == 4 and parts[0] == "rs" and parts[1] == "studies" and parts[3] == "metadata":
            if parts[2] != STUDY_UID:
                self._not_found()
                return
            self._json([STUDY])
            return

        # /rs/studies/{study}/series
        if len(parts) == 4 and parts[0] == "rs" and parts[1] == "studies" and parts[3] == "series":
            if parts[2] != STUDY_UID:
                self._not_found()
                return
            self._json([
                {
                    "0020000E": {"vr": "UI", "Value": [uid]},
                    "00080060": {"vr": "CS", "Value": [modality]},
                    "0008103E": {"vr": "LO", "Value": [description]},
                    "00201209": {"vr": "IS", "Value": [str(count)]},
                }
                for uid, modality, description, count in SERIES
            ])
            return

        # /rs/studies/{study}/series/{series}/instances
        if len(parts) == 6 and parts[1] == "studies" and parts[3] == "series" and parts[5] == "instances":
            match = [entry for entry in SERIES if entry[0] == parts[4]]
            if parts[2] != STUDY_UID or not match:
                self._not_found()
                return
            count = match[0][3]
            self._json([
                {
                    "00080018": {"vr": "UI", "Value": ["%s.%d" % (parts[4], number)]},
                    "00200013": {"vr": "IS", "Value": [str(number)]},
                    "00280010": {"vr": "US", "Value": [240]},
                    "00280011": {"vr": "US", "Value": [240]},
                }
                for number in range(1, count + 1)
            ])
            return

        # /rs/studies/{study}/series/{series}/instances/{instance}/rendered
        if len(parts) == 8 and parts[7] == "rendered":
            if parts[2] != STUDY_UID:
                self._not_found()
                return
            number = 1
            tail = parts[6].rsplit(".", 1)
            if len(tail) == 2 and tail[1].isdigit():
                number = int(tail[1])
            body = rendered_frame(number)
            self.send_response(200)
            self.send_header("Content-Type", "image/png")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return

        self._not_found()

    def _json(self, payload, extra_headers=None):
        body = json.dumps(payload).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/dicom+json")
        self.send_header("Content-Length", str(len(body)))
        for name, value in (extra_headers or {}).items():
            self.send_header(name, value)
        self.end_headers()
        self.wfile.write(body)

    def _not_found(self):
        body = b'{"error":"not found"}'
        self.send_response(404)
        self.send_header("Content-Type", "application/dicom+json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (self.command, self.path))


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8099
    HTTPServer(("127.0.0.1", port), Handler).serve_forever()
