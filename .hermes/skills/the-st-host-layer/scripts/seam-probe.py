#!/usr/bin/env python3
"""Probe client for the-st's seam: ws://127.0.0.1:<port>/seam?token=<token>.

A throwaway browser for machine-state questions: commands, projections (debug-*),
posts (keys, pointer, stick, blur), binary frame compose, and a PCM-peak reading per
frame. Import it from a scratch script or use the small CLI.

Traps baked in (each one cost a retry):
- command AND projection arguments go in the JSON field `arg` (never `argument`).
- SeamEvent numeric fields are decoded with GetInt32: JSON floats (`-287.0`) throw and
the post is dropped with NO post-ack; send ints only.
- `welcome` carries no `id`; match replies on `id` (the reader resolves a future).
- The binary frame header after `TSTF` is `<HBBHHIddHII` (frameMs is f64) = 42 bytes,
then rects (u16 x,y,w,h each), payload (w*h*4 per rect, RGBA), then the PCM tail
(2 * pcmCount int16). The first message after connect is a full-raster rect; paste
deltas into your own buffer (Image.size is (w,h) — compare with (w,h)).

Usage:
  python3 seam-probe.py --port 8081 --token <t> status
  python3 seam-probe.py --port 8081 --token <t> projection debug-mem 44e:4
  python3 seam-probe.py --port 8081 --token <t> command power off
  python3 seam-probe.py --port 8081 --token <t> frame out.png      # compose + save
  python3 seam-probe.py --port 8081 --token <t> pcm 3              # peak per frame, 3 s
  python3 seam-probe.py --port 8081 --token <t> screen out.bin     # 32 000 bytes at _v_bas_ad
"""
import argparse, asyncio, json, struct


def parse_header(msg):
    """(version, raster, flags, cols, rows, frame, first_tick, frame_ms, rects, plen, pcm)."""
    return struct.unpack_from("<HBBHHIddHII", msg, 4)


class Seam:
    def __init__(self, port, token):
        self.url = f"ws://127.0.0.1:{port}/seam?token={token}"
        self.ws = None
        self.next_id = 1
        self.pending = {}
        self.buf = None
        self.pcm = []          # (frame, pcmCount, peak abs sample)

    async def __aenter__(self):
        import websockets
        self.ws = await websockets.connect(self.url, max_size=None)
        self.task = asyncio.create_task(self._reader())
        await self.ws.send(json.dumps({"type": "hello", "audioRate": 48000, "width": 1400,
                                       "height": 1000, "extensions": ""}))
        await asyncio.sleep(0.2)
        return self

    async def __aexit__(self, *exc):
        await self.ws.close()

    async def _reader(self):
        async for msg in self.ws:
            if isinstance(msg, (bytes, bytearray)):
                self._binary(msg)
            else:
                d = json.loads(msg)
                if d.get("type") == "welcome":
                    continue
                fut = self.pending.get(d.get("id"))
                if fut and not fut.done():
                    fut.set_result(d)

    def _binary(self, msg):
        if msg[:4] != b"TSTF":
            return
        ver, raster, flags, cols, rows, frame, tick, ms, nrects, plen, pcm = parse_header(msg)
        self.last_frame = frame
        if self.buf is None or self.buf.size != (cols, rows):
            from PIL import Image
            self.buf = Image.new("RGB", (cols, rows), (0, 0, 0))
        off = 42
        rects = []
        for _ in range(nrects):
            x, y, w, h = struct.unpack_from("<HHHH", msg, off); off += 8
            rects.append((x, y, w, h))
        payload = msg[off:off + plen]; off += plen
        pos = 0
        from PIL import Image
        for (x, y, w, h) in rects:
            data = payload[pos:pos + w * h * 4]; pos += w * h * 4
            self.buf.paste(Image.frombytes("RGBA", (w, h), data).convert("RGB"), (x, y))
        tail = msg[off:]
        peak = 0
        if len(tail) >= 2:
            s = struct.unpack_from(f"<{len(tail) // 2}h", tail, 0)
            peak = max(abs(v) for v in s)
        self.pcm.append((frame, pcm, peak))

    async def req(self, obj, timeout=15):
        rid = self.next_id; self.next_id += 1
        obj = dict(obj); obj["id"] = rid
        fut = asyncio.get_running_loop().create_future()
        self.pending[rid] = fut
        await self.ws.send(json.dumps(obj))
        return await asyncio.wait_for(fut, timeout)

    async def command(self, name, arg=None):
        o = {"type": "command", "name": name}
        if arg is not None:
            o["arg"] = str(arg)
        return await self.req(o)

    async def projection(self, kind, arg=None):
        o = {"type": "projection", "kind": kind}
        if arg is not None:
            o["arg"] = arg            # `argument` is silently ignored
        return await self.req(o)

    async def post(self, events):
        return await self.req({"type": "post", "events": events})

    async def key(self, ch, held=0, gap=0.08):
        await self.post([{"kind": "key-down", "character": ch, "block": 0, "held": int(held), "at": 1.0}])
        await asyncio.sleep(gap)
        await self.post([{"kind": "key-up", "character": ch, "block": 0, "held": int(held), "at": 1.0}])

    async def pointer(self, dx=0, dy=0, button=0):
        # host pixels, ints only; the seam divides by PointerScale (Display/picture * zoom)
        return await self.post([{"kind": "pointer", "dx": int(dx), "dy": int(dy), "button": int(button), "at": 1.0}])

    async def double_click(self, gap=0.08):
        for _ in range(2):
            await self.pointer(button=2); await asyncio.sleep(gap)
            await self.pointer(button=0); await asyncio.sleep(gap)

    async def fetch_screen(self, rows=400, cols=640):
        """Mono 640x400 screen at _v_bas_ad ($00044E): 32 000 bytes; bit 1 = ink, bit 0 = white."""
        v = (await self.projection("debug-mem", "44e:4"))["value"]
        base = struct.unpack(">I", bytes.fromhex(v["bytes"]))[0]
        data = bytearray()
        stride = cols // 8
        for off in range(0, rows * stride, 256):
            r = await self.projection("debug-mem", f"{base + off:x}:{min(256, rows * stride - off)}")
            data += bytes.fromhex(r["value"]["bytes"])
        return bytes(data)


async def cli(a):
    async with Seam(a.port, a.token) as s:
        if a.cmd == "status":
            print(json.dumps((await s.projection("status"))["value"]))
        elif a.cmd == "projection":
            print(json.dumps(await s.projection(a.args[0], a.args[1] if len(a.args) > 1 else None)))
        elif a.cmd == "command":
            print(json.dumps(await s.command(a.args[0], a.args[1] if len(a.args) > 1 else None)))
        elif a.cmd == "frame":
            await asyncio.sleep(0.5)
            s.buf.save(a.args[0]); print("saved", a.args[0], s.buf.size)
        elif a.cmd == "pcm":
            await asyncio.sleep(float(a.args[0]) if a.args else 2.0)
            loud = [p for p in s.pcm if p[2] > 8]
            print(f"frames {len(s.pcm)} loud {len(loud)} peak {max((p[2] for p in s.pcm), default=0)}")
            print("loud sample", loud[:16])
        elif a.cmd == "screen":
            data = await s.fetch_screen()
            open(a.args[0], "wb").write(data)
            print("saved", a.args[0], len(data))


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--port", type=int, default=8081)
    p.add_argument("--token", required=True)
    p.add_argument("cmd", choices=["status", "projection", "command", "frame", "pcm", "screen"])
    p.add_argument("args", nargs="*")
    asyncio.run(cli(p.parse_args()))
