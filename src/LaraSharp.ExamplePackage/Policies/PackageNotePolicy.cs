using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.ExamplePackage.Models;

namespace LaraSharp.ExamplePackage.Policies;

public sealed class PackageNotePolicy : Policy<User, PackageNote>
{
    public bool ViewAsync(User user, PackageNote note)
        => user.EmailVerifiedAt.HasValue && !string.IsNullOrWhiteSpace(note.Text);
}
