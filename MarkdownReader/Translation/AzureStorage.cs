using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MarkdownReader.Translation;

internal static class AzureFiles
{
	internal static readonly string DefaultDirectory = Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownReader", "Azure");

	internal static void Write(string path, byte[] bytes)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		var temp = path + "." + Guid.NewGuid().ToString("N");
		try
		{
			using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				stream.Write(bytes);
				stream.Flush(true);
			}
			File.Move(temp, path, true);
		}
		finally { File.Delete(temp); }
	}
}

internal sealed class AzureCredentialStore(string directory)
{
	private readonly string path = Path.Combine(directory, "credential.bin");
	internal bool Exists => File.Exists(path);

	// Rotate the cache namespace on every save, even when replacing the same key.
	internal string CacheEpoch => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

	internal void Save(string key)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		var bytes = Encoding.UTF8.GetBytes(key);
		try { AzureFiles.Write(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
		finally { CryptographicOperations.ZeroMemory(bytes); }
	}

	internal string Read()
	{
		var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
		try { return Encoding.UTF8.GetString(bytes); }
		finally { CryptographicOperations.ZeroMemory(bytes); }
	}

	internal void Remove()
	{ if (Directory.Exists(directory)) File.Delete(path); }
}

internal sealed class AzureUsage(string directory, int budget = 1_800_000)
{
	private sealed record State(string Month, long Used, DateTimeOffset Next);
	private string Ledger => Path.Combine(directory, "usage.json");
	internal int Budget => budget;

	private State Read(DateTimeOffset now)
	{
		var month = now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
		var state = File.Exists(Ledger) ? JsonSerializer.Deserialize<State>(File.ReadAllBytes(Ledger))
			?? throw new InvalidDataException("Invalid usage ledger.") : new State(month, 0, now);
		if (state.Used < 0 || string.IsNullOrEmpty(state.Month)) throw new InvalidDataException("Invalid usage ledger.");
		return state.Month == month ? state : state with { Month = month, Used = 0 };
	}

	internal long EstimatedUsage => Read(DateTimeOffset.UtcNow).Used;

	// Hold the lease through the HTTP attempt so separate reader windows also share one flight.
	internal async Task<T> AttemptAsync<T>(int cost, Func<Task<T>> send, CancellationToken token)
	{
		Directory.CreateDirectory(directory);
		FileStream lease;
		while (true)
		{
			token.ThrowIfCancellationRequested();
			try { lease = File.Open(Path.Combine(directory, "usage.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); break; }
			catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33) { await Task.Delay(50, token); }
		}
		using (lease)
		{
			var now = DateTimeOffset.UtcNow;
			var state = Read(now);
			var delay = state.Next - now;
			if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
			now = DateTimeOffset.UtcNow;
			state = Read(now);
			if (cost > budget - state.Used) throw new InvalidOperationException("Azure monthly local budget exhausted.");
			token.ThrowIfCancellationRequested();
			AzureFiles.Write(Ledger, JsonSerializer.SerializeToUtf8Bytes(
				new State(state.Month, state.Used + cost, now.AddMilliseconds(2.1 * cost))));
			return await send();
		}
	}
}