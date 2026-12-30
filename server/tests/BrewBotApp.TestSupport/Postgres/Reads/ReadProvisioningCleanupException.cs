namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class ReadProvisioningCleanupException : AggregateException
{
    private const string neutralMessage =
        "Provisioning failed and ownership-verified cleanup threw an exception; failing closed without Failed rewrite.";

    public ReadProvisioningCleanupException(Exception provisioningError, Exception cleanupError)
        : base(neutralMessage, provisioningError, cleanupError) { }

    public override string Message => neutralMessage;

    public override string ToString() =>
        $"{typeof(ReadProvisioningCleanupException).FullName}: {neutralMessage}";
}
