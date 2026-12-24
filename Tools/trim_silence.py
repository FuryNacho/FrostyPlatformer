"""
trim_silence.py — Klipper bort tystnaden i slutet av wav-filer.

Spelet startar inte om ett ljud som redan spelas. Rullar tystnad efter ett kort ljud
blir därför nästa likadana ljud tyst.

Körs med: python Tools/trim_silence.py fil.wav [fler.wav ...]
Kräver: inget utöver Python-standardbiblioteket.

Bara filerna som nämns ändras. Bara ramar där alla kanaler är exakt 0 klipps, så allt
som hörs är kvar. Andra delar av filen (till exempel LIST) följer med oförändrade.
En fil som redan är trimmad skrivs inte om.
Kör inte på musiken: tystnaden där är pausen mellan låtarna.
"""

import os
import struct
import sys

PCM = 1


def read_chunks(raw):
    """Delar upp filen i dess delar: [(namn, innehåll), ...]."""
    if raw[:4] != b"RIFF" or raw[8:12] != b"WAVE":
        raise ValueError("är ingen wav-fil")
    chunks, pos = [], 12
    while pos + 8 <= len(raw):
        name, size = struct.unpack_from("<4sI", raw, pos)
        body = raw[pos + 8:pos + 8 + size]
        if len(body) != size:
            raise ValueError("är avklippt")
        chunks.append((name, body))
        pos += 8 + size + size % 2      # delar med udda längd fylls ut med en byte
    return chunks


def build_wav(chunks):
    body = b"".join(struct.pack("<4sI", name, len(data)) + data + b"\0" * (len(data) % 2)
                    for name, data in chunks)
    return struct.pack("<4sI4s", b"RIFF", 4 + len(body), b"WAVE") + body


def frame_format(fmt):
    """Bytes per ram och ramar per sekund. En ram är ett prov från varje kanal."""
    kind, channels, rate, _, frame_size, bits = struct.unpack_from("<HHIIHH", fmt)
    # I 8 bitar är tystnad 128, inte 0.
    if kind != PCM or bits not in (16, 24, 32) or frame_size != channels * bits // 8:
        raise ValueError("har ett format som verktyget inte klarar")
    return frame_size, rate


def without_silent_end(data, frame_size):
    sounding = len(data.rstrip(b"\0"))
    frames = -(-sounding // frame_size)     # avrundat uppåt, så att sista ramen blir hel
    return data[:frames * frame_size]


def trim(path):
    with open(path, "rb") as f:
        chunks = read_chunks(f.read())
    parts = dict(chunks)
    if len(parts) != len(chunks) or b"fmt " not in parts or b"data" not in parts:
        raise ValueError("saknar en del eller har dubbla delar")

    frame_size, rate = frame_format(parts[b"fmt "])
    before = parts[b"data"]
    after = without_silent_end(before, frame_size)
    if not after:
        raise ValueError("är helt tyst")
    if len(after) == len(before):
        return "redan trimmad"

    raw = build_wav([(name, after if name == b"data" else data) for name, data in chunks])
    with open(path, "wb") as f:
        f.write(raw)
    seconds = frame_size * rate
    return f"{len(before) / seconds:.3f} s -> {len(after) / seconds:.3f} s"


def main(paths):
    if not paths:
        print("Ange filerna som ska trimmas: python Tools/trim_silence.py fil.wav [fler.wav ...]")
        return 1
    failed = False
    for path in paths:
        try:
            print(f"  {os.path.basename(path)}: {trim(path)}")
        except (OSError, ValueError) as error:
            failed = True
            print(f"  {os.path.basename(path)}: ORÖRD, {error}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
