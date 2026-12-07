using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinNewsReader.Core;

/// <summary>
/// Metadata written by the owning WinNewsReader instance in its data directory so a later launch can tell whether
/// the running copy is the same build or a different version/install location.
/// </summary>
public sealed record InstanceInfo(int ProcessId, string ExecutablePath, string Version)
{
	public const string FileName = "instance.json";

	public static string FilePath(string dataDirectory) => Path.Combine(dataDirectory, FileName);

	public static InstanceInfo? Read(string dataDirectory)
	{
		var path = FilePath(dataDirectory);
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<InstanceInfo>(File.ReadAllText(path));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	public static void Write(string dataDirectory, InstanceInfo info)
	{
		try
		{
			Directory.CreateDirectory(dataDirectory);
			var path = FilePath(dataDirectory);
			var temp = path + ".tmp";
			File.WriteAllText(temp, JsonSerializer.Serialize(info));
			File.Move(temp, path, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Best effort: the app still runs without the metadata file.
		}
	}

	public static void DeleteIfOwned(string dataDirectory, int processId)
	{
		try
		{
			var existing = Read(dataDirectory);
			if (existing is null || existing.ProcessId == processId)
			{
				var path = FilePath(dataDirectory);
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Best effort on shutdown.
		}
	}
}

public enum SingleInstanceCommand
{
	Launch,
	Exit,
}

public sealed record SingleInstanceMessage(SingleInstanceCommand Command, IReadOnlyList<string> Targets)
{
	private sealed record ControlPayload([property: JsonPropertyName("command")] string Command);

	/// <summary>Serializes a normal launch handoff as a JSON string array so older versions still understand it.</summary>
	public static string SerializeLaunch(IReadOnlyList<string> targets) => JsonSerializer.Serialize(targets);

	/// <summary>Serializes a clean-exit request as a JSON object (older versions ignore it as invalid array JSON).</summary>
	public static string SerializeExit() => JsonSerializer.Serialize(new ControlPayload("exit"));

	/// <summary>Parses either a legacy string-array launch payload or a control object payload.</summary>
	public static SingleInstanceMessage? Parse(string payload)
	{
		var trimmed = payload.Trim();
		if (trimmed.Length == 0)
		{
			return null;
		}
		try
		{
			if (trimmed[0] == '[')
			{
				var targets = JsonSerializer.Deserialize<List<string>>(trimmed) ?? [];
				return new SingleInstanceMessage(SingleInstanceCommand.Launch, targets);
			}
			if (trimmed[0] == '{')
			{
				var control = JsonSerializer.Deserialize<ControlPayload>(trimmed);
				if (string.Equals(control?.Command, "exit", StringComparison.OrdinalIgnoreCase))
				{
					return new SingleInstanceMessage(SingleInstanceCommand.Exit, []);
				}
			}
		}
		catch (JsonException)
		{
			// Ignore malformed payloads.
		}
		return null;
	}
}

/// <summary>Decides when a second launch should ask to replace the running instance instead of handing off to it.</summary>
public static class SingleInstanceProtocol
{
	/// <summary>Strips build metadata (+commit) from a version string.</summary>
	public static string NormalizeVersion(string? version)
	{
		if (string.IsNullOrWhiteSpace(version))
		{
			return "";
		}
		var plus = version.IndexOf('+');
		return (plus >= 0 ? version[..plus] : version).Trim();
	}

	/// <summary>
	/// True when the newly launched process should ask the user to close the running instance instead of forwarding
	/// arguments to it: after an install (first run), or when the running copy is a different version or install folder.
	/// </summary>
	public static bool ShouldPromptToReplace(InstanceInfo current, InstanceInfo? running, bool isFirstRunAfterInstall)
	{
		if (isFirstRunAfterInstall)
		{
			return true;
		}
		if (running is null)
		{
			return false;
		}
		var currentVersion = NormalizeVersion(current.Version);
		var runningVersion = NormalizeVersion(running.Version);
		if (currentVersion.Length > 0 && runningVersion.Length > 0
			&& !string.Equals(currentVersion, runningVersion, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(current.ExecutablePath) && !string.IsNullOrWhiteSpace(running.ExecutablePath)
			&& !PathsEqual(current.ExecutablePath, running.ExecutablePath))
		{
			return true;
		}
		return false;
	}

	public static string ReplacePromptMessage(InstanceInfo current, InstanceInfo? running)
	{
		var currentVersion = NormalizeVersion(current.Version);
		var runningVersion = NormalizeVersion(running?.Version);
		if (runningVersion.Length > 0 && currentVersion.Length > 0
			&& !string.Equals(currentVersion, runningVersion, StringComparison.OrdinalIgnoreCase))
		{
			return $"Another version of WinNewsReader ({runningVersion}) is already running.\n\nClose it and start WinNewsReader {currentVersion}?";
		}
		if (currentVersion.Length > 0)
		{
			return $"Another copy of WinNewsReader is already running.\n\nClose it and start WinNewsReader {currentVersion}?";
		}
		return "Another copy of WinNewsReader is already running.\n\nClose it and start this copy?";
	}

	internal static bool PathsEqual(string a, string b)
	{
		try
		{
			var fullA = Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			var fullB = Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			return string.Equals(fullA, fullB, StringComparison.OrdinalIgnoreCase);
		}
		catch (ArgumentException)
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
	}
}
