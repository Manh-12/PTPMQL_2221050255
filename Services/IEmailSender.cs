namespace PTPMQL_MVC.Services;

public interface IEmailSender
{
    Task SendEmailAsync(
        string recipient,
        string subject,
        string htmlBody,
        string textBody,
        CancellationToken cancellationToken = default);
}

public sealed class EmailConfigurationException(string message) : Exception(message);

public sealed class EmailDeliveryException(string message, Exception innerException)
    : Exception(message, innerException);
