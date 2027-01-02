namespace ODC.Gateway.Telegram;

/// <summary>
/// The hosts a button of a message may lead to, read from the settings once, at the start.
/// </summary>
/// <param name="Names">The hosts in the form the address of a button has them (lower case, ASCII); none: every host.</param>
internal sealed record LinkHosts(string[] Names);
