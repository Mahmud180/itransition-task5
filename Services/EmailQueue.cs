using System.Threading.Channels;

namespace Task5.Services;

public record EmailMessage(string To, string ToName, string Subject, string TextBody, string HtmlBody);

// A small in-memory queue. Registration puts the message here and returns right away;
// EmailBackgroundService sends it from the background.
public class EmailQueue
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateUnbounded<EmailMessage>();

    public ValueTask EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(message, cancellationToken);

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}
