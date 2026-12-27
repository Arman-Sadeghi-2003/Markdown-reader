"""Download pinned development fixtures. Verify each file against the upstream blob manifest."""
import hashlib
import pathlib
import sys
from concurrent.futures import ThreadPoolExecutor
import requests

ROOT = pathlib.Path(sys.argv[1])
MODELS = {
    "reference": ("facebook/m2m100_418M", "55c2e61bbf05dfb8d7abccdc3fae6fc8512fd636",
                  ["pytorch_model.bin", "config.json", "generation_config.json", "sentencepiece.bpe.model",
                   "tokenizer_config.json", "special_tokens_map.json", "vocab.json", "README.md"]),
    "onnx": ("optimum/m2m100_418M", "2d3dd17b5da848e6f5786e4348070b8368d28c53",
             ["encoder_model.onnx", "decoder_model.onnx", "vocab.json", "sentencepiece.bpe.model",
              "generation_config.json", "config.json", "README.md"]),
}

def fetch(item):
    path, url, meta = item
    digest = hashlib.sha256() if "lfs" in meta else hashlib.sha1(f"blob {meta['size']}\0".encode())
    expected = meta["lfs"]["sha256"] if "lfs" in meta else meta["blobId"]
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.exists():
        with path.open("rb") as source:
            for chunk in iter(lambda: source.read(1024 * 1024), b""):
                digest.update(chunk)
        if digest.hexdigest() == expected:
            return
        raise ValueError(f"Existing file failed verification: {path.name}")
    temp = path.with_suffix(path.suffix + ".partial")
    if meta["size"] > 64 * 1024 * 1024:
        # Some proxies buffer whole responses. Bound each transfer and retry independently.
        size = meta["size"]
        step = 2 * 1024 * 1024
        temp = path.with_suffix(path.suffix + ".ranges")
        parts = path.with_suffix(path.suffix + ".parts")
        parts.mkdir(exist_ok=True)
        if not temp.exists() or temp.stat().st_size != size:
            with temp.open("wb") as target:
                target.truncate(size)
            for marker in parts.glob("*.ok"):
                marker.unlink()
        def part(start):
            end = min(start + step, size) - 1
            marker = parts / f"{start}-{end}.ok"
            if marker.exists():
                return
            cursor = start
            for attempt in range(10):
                try:
                    headers = {"Range": f"bytes={cursor}-{end}"}
                    with requests.get(url + f"?range={cursor}-{end}", headers=headers,
                                      stream=True, timeout=(20, 45)) as response:
                        expected_range = f"bytes {cursor}-{end}/{size}"
                        if response.status_code != 206 or response.headers.get("Content-Range") != expected_range:
                            raise ValueError(f"Invalid range response {response.status_code}")
                        with temp.open("r+b") as target:
                            target.seek(cursor)
                            for chunk in response.iter_content(64 * 1024):
                                if cursor + len(chunk) > end + 1:
                                    raise ValueError("Oversized range response")
                                target.write(chunk)
                                cursor += len(chunk)
                    if cursor != end + 1:
                        raise ValueError("Truncated range")
                    marker.touch()
                    return
                except (requests.RequestException, ValueError):
                    if attempt == 9:
                        raise
        with ThreadPoolExecutor(max_workers=8) as pool:
            list(pool.map(part, range(0, size, step)))
        with temp.open("rb") as source:
            for chunk in iter(lambda: source.read(1024 * 1024), b""):
                digest.update(chunk)
    else:
        with requests.get(url, stream=True, timeout=(20, 120)) as reply:
            reply.raise_for_status()
            with temp.open("wb") as target:
                for chunk in reply.iter_content(1024 * 1024):
                    digest.update(chunk)
                    target.write(chunk)
    if digest.hexdigest() != expected:
        raise ValueError(f"Download failed verification: {path.name}")
    temp.replace(path)
    print(path.name, meta["size"], flush=True)

jobs = []
for folder, (repo, rev, files) in MODELS.items():
    info = requests.get(f"https://huggingface.co/api/models/{repo}/revision/{rev}", params={"blobs":"true"}, timeout=30)
    info.raise_for_status()
    manifest = info.json()
    assert manifest["sha"] == rev
    by_name = {f["rfilename"]: f for f in manifest["siblings"]}
    for name in files:
        jobs.append((ROOT / folder / name, f"https://huggingface.co/{repo}/resolve/{rev}/{name}", by_name[name]))
with ThreadPoolExecutor(max_workers=4) as pool:
    list(pool.map(fetch, jobs))
