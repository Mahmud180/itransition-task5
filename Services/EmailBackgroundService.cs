using System.Net.Http.Headers;
using System.Net.Http.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Task5.Services;

public class EmailBackgroundService : BackgroundService
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly EmailQueue _queue;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<EmailBackgroundService> _logger;

    public EmailBackgroundService(
        EmailQueue queue,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<EmailBackgroundService> logger)
    {
        _queue = queue;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await SendWithRetriesAsync(email, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Could not send e-mail to {To}", email.To);
            }
        }
    }

    private async Task SendWithRetriesAsync(EmailMessage email, CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await SendAsync(email, cancellationToken);
                _logger.LogInformation("Confirmation e-mail sent to {To}", email.To);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is not OperationCanceledException)
            {
                _logger.LogWarning("E-mail attempt {Attempt} to {To} failed: {Message}", attempt, email.To, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancellationToken);
            }
        }
    }

    private async Task SendAsync(EmailMessage email, CancellationToken cancellationToken)
    {
        var resendApiKey = _configuration["Email:ResendApiKey"];
        if (!string.IsNullOrWhiteSpace(resendApiKey))
        {
            await SendWithResendAsync(email, resendApiKey, cancellationToken);
            return;
        }

        var host = _configuration["Smtp:Host"] ?? "smtp.gmail.com";
        var port = int.TryParse(_configuration["Smtp:Port"], out var parsedPort) ? parsedPort : 587;
        var user = _configuration["Smtp:User"] ?? "";
        var password = _configuration["Smtp:Password"] ?? "";
        var fromAddress = _configuration["Smtp:From"] ?? user;
        var fromName = _configuration["Smtp:FromName"] ?? "User Management";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromAddress));
        message.To.Add(new MailboxAddress(email.ToName, email.To));
        message.Subject = email.Subject;
        message.Body = new BodyBuilder
        {
            TextBody = email.TextBody,
            HtmlBody = email.HtmlBody,
        }.ToMessageBody();

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            if (!_environment.IsDevelopment())
                throw new InvalidOperationException("SMTP is not configured. Set Smtp__User and Smtp__Password.");

            // Local development without SMTP settings: keep the message in outbox/ instead.
            await SaveToOutboxAsync(email, cancellationToken);
            _logger.LogInformation("SMTP is not configured; e-mail for {To} saved to the outbox folder", email.To);
            return;
        }

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, SecureSocketOptions.StartTls, cancellationToken);
        await client.AuthenticateAsync(user, password, cancellationToken);
        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }

    // Sends through the Resend HTTPS API. Used on Render, where outbound SMTP ports are blocked.
    private async Task SendWithResendAsync(EmailMessage email, string apiKey, CancellationToken cancellationToken)
    {
        var from = _configuration["Email:From"] ?? "User Management <onboarding@resend.dev>";
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
        {
            Content = JsonContent.Create(new
            {
                from,
                to = new[] { email.To },
                subject = email.Subject,
                text = email.TextBody,
                html = email.HtmlBody,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await HttpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Resend API returned {(int)response.StatusCode}: {details}");
        }
    }

    private async Task SaveToOutboxAsync(EmailMessage email, CancellationToken cancellationToken)
    {
        var directory = _configuration["Email:OutboxDir"];
        if (string.IsNullOrWhiteSpace(directory))
            directory = Path.Combine(_environment.ContentRootPath, "outbox");

        Directory.CreateDirectory(directory);
        var safeTo = string.Concat(email.To.Select(c => char.IsLetterOrDigit(c) || c is '.' or '@' or '-' or '_' ? c : '_'));
        var file = Path.Combine(directory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{safeTo}.txt");
        var content = $"To: {email.To}\r\nSubject: {email.Subject}\r\n\r\n{email.TextBody}";
        await File.WriteAllTextAsync(file, content, cancellationToken);
    }
}
