using WinNewsReader.Core;

namespace WinNewsReader.Store.Tests;

public sealed class SingleInstanceProtocolTests : IDisposable
{
	private readonly string _directory = Path.Combine(Path.GetTempPath(), "wnr-single-instance-tests-" + Guid.NewGuid().ToString("N"));

	public void Dispose()
	{
		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	[Fact]
	public void LaunchMessageRoundTripsAsLegacyJsonArray()
	{
		var payload = SingleInstanceMessage.SerializeLaunch(["feed://example.com/rss", @"C:\Themes\Night.nnwtheme"]);
		Assert.StartsWith("[", payload);

		var parsed = SingleInstanceMessage.Parse(payload);
		Assert.NotNull(parsed);
		Assert.Equal(SingleInstanceCommand.Launch, parsed.Command);
		Assert.Equal(["feed://example.com/rss", @"C:\Themes\Night.nnwtheme"], parsed.Targets);
	}

	[Fact]
	public void ExitMessageRoundTripsAsControlObject()
	{
		var payload = SingleInstanceMessage.SerializeExit();
		Assert.Equal("""{"command":"exit"}""", payload);

		var parsed = SingleInstanceMessage.Parse(payload);
		Assert.NotNull(parsed);
		Assert.Equal(SingleInstanceCommand.Exit, parsed.Command);
		Assert.Empty(parsed.Targets);
	}

	[Fact]
	public void DocumentedLowercaseExitPayloadIsParsed()
	{
		var parsed = SingleInstanceMessage.Parse("""{"command":"exit"}""");

		Assert.NotNull(parsed);
		Assert.Equal(SingleInstanceCommand.Exit, parsed.Command);
		Assert.Empty(parsed.Targets);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("not json")]
	[InlineData("{\"command\":\"unknown\"}")]
	public void InvalidPayloadsAreIgnored(string payload) => Assert.Null(SingleInstanceMessage.Parse(payload));

	[Fact]
	public void SameExecutableAndVersionDoesNotPrompt()
	{
		var current = new InstanceInfo(200, @"C:\Apps\WinNewsReader\WinNewsReader.exe", "1.0.6");
		var running = new InstanceInfo(100, @"c:\apps\winnewsreader\WinNewsReader.exe", "1.0.6");

		Assert.False(SingleInstanceProtocol.ShouldPromptToReplace(current, running, isFirstRunAfterInstall: false));
	}

	[Fact]
	public void FirstRunAfterInstallAlwaysPrompts()
	{
		var current = new InstanceInfo(200, @"C:\Apps\WinNewsReader\WinNewsReader.exe", "1.0.6");
		var running = new InstanceInfo(100, @"C:\Apps\WinNewsReader\WinNewsReader.exe", "1.0.6");

		Assert.True(SingleInstanceProtocol.ShouldPromptToReplace(current, running, isFirstRunAfterInstall: true));
		Assert.True(SingleInstanceProtocol.ShouldPromptToReplace(current, running: null, isFirstRunAfterInstall: true));
	}

	[Fact]
	public void DifferentVersionPromptsWithBothVersions()
	{
		var current = new InstanceInfo(200, @"C:\Apps\WinNewsReader\WinNewsReader.exe", "1.0.6+abc123");
		var running = new InstanceInfo(100, @"C:\Apps\WinNewsReader\WinNewsReader.exe", "1.0.5");

		Assert.True(SingleInstanceProtocol.ShouldPromptToReplace(current, running, isFirstRunAfterInstall: false));
		var message = SingleInstanceProtocol.ReplacePromptMessage(current, running);
		Assert.Contains("1.0.5", message);
		Assert.Contains("1.0.6", message);
		Assert.DoesNotContain("abc123", message);
	}

	[Fact]
	public void DifferentInstallLocationPromptsEvenWithSameVersion()
	{
		var current = new InstanceInfo(200, @"C:\Users\me\AppData\Local\WinNewsReaderApp\current\WinNewsReader.exe", "1.0.6");
		var running = new InstanceInfo(100, @"D:\Portable\WinNewsReader\WinNewsReader.exe", "1.0.6");

		Assert.True(SingleInstanceProtocol.ShouldPromptToReplace(current, running, isFirstRunAfterInstall: false));
		var message = SingleInstanceProtocol.ReplacePromptMessage(current, running);
		Assert.Contains("Another copy of WinNewsReader is already running.", message);
		Assert.Contains("1.0.6", message);
	}

	[Fact]
	public void InstanceInfoWriteReadAndDeleteIfOwned()
	{
		var first = new InstanceInfo(101, @"C:\Apps\WinNewsReader.exe", "1.0.6");
		InstanceInfo.Write(_directory, first);
		Assert.Equal(first, InstanceInfo.Read(_directory));

		// Deleting with a different PID leaves the current owner's file intact.
		InstanceInfo.DeleteIfOwned(_directory, 202);
		Assert.Equal(first, InstanceInfo.Read(_directory));

		// Deleting with the owning PID removes it.
		InstanceInfo.DeleteIfOwned(_directory, 101);
		Assert.Null(InstanceInfo.Read(_directory));
	}
}
