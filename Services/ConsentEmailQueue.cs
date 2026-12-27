using System.Text.Json;

namespace NMHL.Services;

// Persistent, single-worker notification queue. Consent is saved before enqueueing;
// SMTP runs outside the HTTP request. Keep this private directory across deployments.
public sealed class ConsentEmailQueue : BackgroundService
{
    private readonly string _directory;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ConsentEmailQueue> _logger;
    private readonly SemaphoreSlim _signal = new(0, 1);

    public ConsentEmailQueue(IWebHostEnvironment environment, IConfiguration configuration,
        IServiceScopeFactory scopes, ILogger<ConsentEmailQueue> logger)
    {
        var configured = configuration["ConsentEmailQueue:Directory"];
        _directory = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "ConsentEmails") : configured);
        _scopes = scopes;
        _logger = logger;
    }

    public async Task EnqueueAsync(string email, string subject, string html)
    {
        Directory.CreateDirectory(_directory);
        var item = new QueuedConsentEmail
        {
            Email = email,
            Subject = subject,
            Html = html,
            NextAttemptUtc = DateTime.UtcNow
        };
        var path = Path.Combine(_directory, DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")
            + "-" + Guid.NewGuid().ToString("N") + ".json");
        await StoreAsync(path, item, CancellationToken.None);
        if (_signal.CurrentCount == 0)
        {
            try { _signal.Release(); } catch (SemaphoreFullException) { }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                foreach (var path in Directory.EnumerateFiles(_directory, "*.json").OrderBy(p => p))
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await DeliverAsync(path, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogError(ex, "Consent email queue could not be processed"); }
            try { await _signal.WaitAsync(TimeSpan.FromSeconds(10), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task DeliverAsync(string path, CancellationToken token)
    {
        // A sidecar lock prevents concurrent workers/recycling IIS processes sending the same file.
        FileStream lease;
        try
        {
            lease = new FileStream(path + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException) { return; }
        using (lease)
        {
            if (!File.Exists(path)) return;
            QueuedConsentEmail? item;
            try { item = JsonSerializer.Deserialize<QueuedConsentEmail>(await File.ReadAllTextAsync(path, token)); }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Invalid consent email queue item; retained for investigation");
                File.Move(path, path + ".invalid", true);
                return;
            }
            if (item == null || item.NextAttemptUtc > DateTime.UtcNow) return;
            try
            {
                using var scope = _scopes.CreateScope();
                var email = scope.ServiceProvider.GetRequiredService<IEmailService>();
                await email.SendEmailAsync(item.Email, item.Subject, item.Html);
                File.Delete(path); // Remove only after the email service reports success.
            }
            catch (Exception ex)
            {
                item.Attempts = Math.Min(item.Attempts + 1, 1000);
                item.NextAttemptUtc = DateTime.UtcNow.AddSeconds(Math.Min(300, 15 * item.Attempts));
                await StoreAsync(path, item, token);
                _logger.LogWarning(ex, "Consent email delivery failed; queued for retry (attempt {Attempt})", item.Attempts);
            }
        }
    }

    private static async Task StoreAsync(string path, QueuedConsentEmail item, CancellationToken token)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(item), token);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public sealed class QueuedConsentEmail
    {
        public string Email { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Html { get; set; } = "";
        public int Attempts { get; set; }
        public DateTime NextAttemptUtc { get; set; }
    }
}
