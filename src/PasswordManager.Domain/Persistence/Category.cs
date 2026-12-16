namespace PasswordManager.Domain.Persistence;

/// <summary>
/// The persistence-facing representation of a category. Category names are not
/// classified as sensitive credential data, so <paramref name="Name"/> is stored
/// in plaintext for lookup and ordering. Case-insensitive uniqueness is enforced
/// at the database level through a normalized (lower-cased) name.
/// </summary>
/// <param name="Id">
/// The category's identity. <see cref="Guid.Empty"/> signals an unsaved category
/// whose id the database assigns on insert.
/// </param>
/// <param name="Name">The display name (1–50 characters).</param>
public sealed record Category(Guid Id, string Name);
