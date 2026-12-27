using System.Text.Json;
using Microsoft.ML.Tokenizers;
using Microsoft.ML.OnnxRuntime;

if (args.Length != 2 || args[1] is not ("tokens" or "model" or "benchmark"))
    throw new ArgumentException("Expected asset directory and tokens|model|benchmark.");

var root = Path.GetFullPath(args[0]);
var model = Path.Combine(root, "onnx");
var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "onnx-hashes.json")))!;
foreach (var (name, expected) in manifest)
{
    if (args[1] == "tokens" && name.EndsWith(".onnx", StringComparison.Ordinal)) continue;
    using var artifact = File.OpenRead(Path.Combine(model, name));
    var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(artifact));
    if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine($"Bundle verification failed for {name}");
        return 3;
    }
}
var cases = JsonSerializer.Deserialize<Case[]>(File.ReadAllText(Path.Combine(root,
    args[1] == "tokens" ? "tokens.json" : "reference.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
if (cases.Count(c => c.Src == "en" && c.Dst == "fa") != 50 ||
    cases.Count(c => c.Src == "fa" && c.Dst == "en") != 50 || cases.Length != 100)
    throw new InvalidDataException("Expected 50 cases per direction.");

var vocab = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(Path.Combine(model,"vocab.json")))!;
var inverse = vocab.ToDictionary(entry => entry.Value, entry => entry.Key);
using var sp = File.OpenRead(Path.Combine(model, "sentencepiece.bpe.model"));
var normalizer = new ModelNormalizer(sp.Name);
var tokenizer = SentencePieceTokenizer.Create(sp, false, false);
static int Language(string tag) => tag switch { "en" => 128022, "fa" => 128025, _ => throw new ArgumentException(tag) };

if (args[1] != "tokens")
{
    var dll = Path.Combine(root, "native", "onnxruntime", "capi", "onnxruntime.dll");
    System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(InferenceSession).Assembly,
        (name, _, _) => Path.GetFileNameWithoutExtension(name) == "onnxruntime"
            ? System.Runtime.InteropServices.NativeLibrary.Load(dll) : IntPtr.Zero);
}
var loading = System.Diagnostics.Stopwatch.StartNew();
using var options = args[1] != "tokens" ? new SessionOptions { IntraOpNumThreads = 4, InterOpNumThreads = 1 } : null;
using var encoder = args[1] != "tokens" ? new InferenceSession(Path.Combine(model, "encoder_model.onnx"), options) : null;
using var decoder = args[1] != "tokens" ? new InferenceSession(Path.Combine(model, "decoder_model.onnx"), options) : null;
using var run = args[1] != "tokens" ? new RunOptions() : null;
int failures = 0;
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
    if (run != null) run.Terminate = true;
};
if (args[1] == "benchmark")
{
    Console.WriteLine($"Cold graph initialization: {loading.Elapsed.TotalSeconds:F2}s");
    foreach (var target in new[] { 1000, 10000, 50000 })
    {
        int chars = 0, index = 0;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (chars < target)
        {
            var row = cases[index++ % cases.Length];
            if (!Compare(row)) throw new InvalidDataException("Benchmark diverged from reference");
            chars += row.Text.Length;
            if (target == 10000 && timer.Elapsed.TotalSeconds > 120)
            {
                Console.WriteLine($"DEFER: {chars}/{target} input characters in {timer.Elapsed.TotalSeconds:F2}s; CPU latency gate missed.");
                Console.WriteLine($"Peak worker working set: {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64} bytes");
                return 2;
            }
        }
        Console.WriteLine($"{chars} input characters in {timer.Elapsed.TotalSeconds:F2}s ({index} short segments)");
    }
    Console.WriteLine($"Peak worker working set: {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64} bytes");
    return 0;
}
var passed = new Dictionary<string, int> { ["en"] = 0, ["fa"] = 0 };
foreach (var item in cases)
{
    if (Compare(item)) passed[item.Src]++;
    else failures++;
}
Console.WriteLine($"EN->FA {passed["en"]}/50; FA->EN {passed["fa"]}/50");
Console.WriteLine($"{args[1]}: {cases.Length-failures}/{cases.Length} exact; {failures} failures.");
return failures == 0 ? 0 : 1;

bool Compare(Case item)

{
    cancellation.Token.ThrowIfCancellationRequested();
    var pieces = tokenizer.EncodeToTokens(normalizer.Normalize(item.Text), out _);
    long[] ids = [Language(item.Src), .. pieces.Select(p => (long)vocab.GetValueOrDefault(p.Value, 3)), 2];
    bool exact = ids.SequenceEqual(item.Ids);
    if (!exact) Console.WriteLine($"Token mismatch ({item.Src}): {item.Text}");
    if (encoder != null && decoder != null)
    {
        long[] mask = Enumerable.Repeat(1L, ids.Length).ToArray();
        using var tokens = OrtValue.CreateTensorValueFromMemory(ids, [1, ids.Length]);
        using var attention = OrtValue.CreateTensorValueFromMemory(mask, [1, ids.Length]);
        var encInputs = new Dictionary<string,OrtValue> { ["input_ids"] = tokens, ["attention_mask"] = attention };
        using var hidden = encoder.Run(run, encInputs, ["last_hidden_state"]);
        var generated = new List<long> { 2, Language(item.Dst) };
        while (generated.Count < 49)
        {
            using var prefix = OrtValue.CreateTensorValueFromMemory(generated.ToArray(), [1, generated.Count]);
            var inputs = new Dictionary<string,OrtValue> { ["input_ids"] = prefix, ["encoder_hidden_states"] = hidden[0] };
            if (decoder.InputMetadata.ContainsKey("encoder_attention_mask")) inputs.Add("encoder_attention_mask", attention);
            using var outputs = decoder.Run(run, inputs, ["logits"]);
            var values = outputs[0].GetTensorDataAsSpan<float>();
            var last = values.Slice(values.Length - values.Length / generated.Count);
            int best = 0;
            for (int i = 1; i < last.Length; i++) if (last[i] > last[best]) best = i;
            generated.Add(best);
            if (best == 2) break;
        }
        var decoded = string.Concat(generated.Skip(2).Where(id => id != 2)
            .Select(id => inverse.GetValueOrDefault((int)id, "<unk>"))).Replace('▁',' ').TrimStart();
        if (generated[^1] != 2 || !generated.SequenceEqual(item.Output!) || decoded != item.Decoded)
        {
            Console.WriteLine($"Model mismatch ({item.Src}): {item.Text} => {decoded} (reference: {item.Decoded})");
            exact = false;
        }
    }
    return exact;
}

internal sealed record Case(string Src, string Dst, string Text, long[] Ids, long[]? Output, string? Decoded);
