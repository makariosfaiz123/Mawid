namespace Mawid.Domain.ValueObjects;

/// <param name="Phone">Canonical <c>+201XXXXXXXXX</c> form.</param>
public sealed record CustomerInfo(string Name, string Phone, string? Email);
