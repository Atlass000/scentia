namespace Scentia.Identity.Application;

/// <summary>
/// Outcome of a registration. <see cref="PasswordErrors"/> is only filled when the password itself is
/// unacceptable, which says nothing about whether the e-mail address is already registered.
/// </summary>
public sealed record RegistrationResult(IReadOnlyList<string> PasswordErrors)
{
    public bool IsAccepted => PasswordErrors.Count == 0;

    public static RegistrationResult Accepted { get; } = new([]);

    public static RegistrationResult InvalidPassword(IReadOnlyList<string> errors) => new(errors);
}
