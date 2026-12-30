using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>Lets a second start of the app, such as from a Stream Deck, hand its command to the copy that is running.</summary>
static class Remote
{
    const string Pipe = "JustAnotherIconOrganizer.Commands";

    /// <summary>Waits for commands. Only the same Windows user can connect.</summary>
    public static async Task ListenAsync(Func<Command, Task<(bool Ok, string Text)>> run)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                if (await reader.ReadLineAsync(patience.Token) is not { } line) continue;
                var (ok, text) = await run(Command.FromLine(line));
                await pipe.WriteAsync(Encoding.UTF8.GetBytes((ok ? "+" : "-") + text));
                pipe.WaitForPipeDrain();
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine($"Command failed: {e.Message}");
                await Task.Delay(500);
            }
        }
    }

    public static (bool Ok, string Text) Send(Command command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            pipe.Write(Encoding.UTF8.GetBytes(command.ToLine() + "\n"));
            var answer = new StreamReader(pipe, Encoding.UTF8).ReadToEnd();
            return answer.Length > 0 ? (answer[0] == '+', answer[1..]) : (false, "The running copy didn't answer");
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return (false, $"The running copy didn't answer: {e.Message}"); }
    }

    /// <summary>Writes to the console the app was started from, if there is one.</summary>
    public static void Print(string text)
    {
        if (text.Length == 0) return;
        AttachConsole(-1);
        using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        try { output.WriteLine(text); }
        catch (IOException) { }  // started without a console
    }

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int process);
}
