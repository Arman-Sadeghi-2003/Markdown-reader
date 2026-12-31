"""Independent, local-only Transformers reference; write inputs before loading weights."""
import argparse
import csv
import json
import pathlib
import torch
from transformers import M2M100Tokenizer, M2M100ForConditionalGeneration

parser = argparse.ArgumentParser()
parser.add_argument("assets", type=pathlib.Path)
parser.add_argument("--tokens-only", action="store_true")
args = parser.parse_args()
root = args.assets
tokenizer = M2M100Tokenizer.from_pretrained(root / "reference", local_files_only=True)
torch.set_num_threads(4)
rows = []
with pathlib.Path(__file__).with_name("cases.tsv").open(encoding="utf-8-sig") as corpus:
    for en, fa in csv.reader(corpus, delimiter="\t"):
        for src, dst, text in [("en","fa",en),("fa","en",fa)]:
            tokenizer.src_lang = src
            ids = tokenizer(text)["input_ids"]
            rows.append(dict(src=src, dst=dst, text=text, ids=ids))
assert len(rows) == 100
(root / "tokens.json").write_text(json.dumps(rows, ensure_ascii=False), encoding="utf-8")
if not args.tokens_only:
    model = M2M100ForConditionalGeneration.from_pretrained(root / "reference", local_files_only=True).eval()
    with torch.inference_mode():
        for row in rows:
            inputs = torch.tensor([row["ids"]])
            output = model.generate(input_ids=inputs, attention_mask=torch.ones_like(inputs),
                forced_bos_token_id=tokenizer.get_lang_id(row["dst"]), num_beams=1, do_sample=False,
                max_new_tokens=48, use_cache=True, forced_eos_token_id=None)
            row["output"] = output[0].tolist()
            row["decoded"] = tokenizer.decode(row["output"], skip_special_tokens=True)
    (root / "reference.json").write_text(json.dumps(rows, ensure_ascii=False), encoding="utf-8")
print("Reference cases:", len(rows))
