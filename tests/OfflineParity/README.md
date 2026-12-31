# Reproduce the English–Persian CPU spike

Historical T5 feasibility procedure. The native candidate is deferred and is not required for [API Translation System v2](../../docs/design/TRANSLATION_SYSTEM_DESIGN.md). This procedure and measured evidence remain available for reuse assessment.

Run from the repository root on Windows x64 with .NET 10. Use a development directory outside the checkout for assets. The downloader retrieves approximately 4.93 GB of model weights and graphs, plus tokenizer/configuration files. It verifies upstream blob hashes before renaming completed downloads. Interrupted large transfers resume from range markers.

The independent reference used Python 3.13, Transformers 5.15.0, PyTorch 2.13.0 and SentencePiece 0.2.2. Python is used for model acquisition and reference generation. The tested tokenizer is the C# runner.

~~~powershell
$assets = Join-Path $env:TEMP 'MarkdownReader-T5'
python tests/OfflineParity/fetch.py $assets
python tests/OfflineParity/reference.py $assets --tokens-only
dotnet run -c Release --project tests/OfflineParity -- $assets tokens
~~~

For the model comparison, stage the x64 CPU onnxruntime.dll **1.23.2** at `native/onnxruntime/capi/onnxruntime.dll` beneath the asset directory. The runner explicitly loads that path. Use the same version as the managed binding. One development source is the corresponding Windows CPU wheel. A mismatched 1.29.0 DLL crashed during initialization on the test machine.

~~~powershell
python -m pip install --no-deps --target "$assets/native" onnxruntime==1.23.2
python tests/OfflineParity/reference.py $assets
dotnet run -c Release --project tests/OfflineParity -- $assets model
~~~

The reference uses greedy decoding with the target language token forced, one beam, and a 48-new-token cap. The runner compares input IDs, generated IDs through EOS, and decoded strings. A cap hit counts as a failure. The model-mode exit code is zero only when all 100 cases pass. The corpus tests implementation parity; bilingual quality review and the clean-machine performance gate are separate.

Use `benchmark` in place of `model` for repeated mixed-direction CPU workloads. The worker stops with exit code 2 if the 10k run exceeds 120 seconds. Model files are checked against the pinned SHA-256 manifest before inference.
