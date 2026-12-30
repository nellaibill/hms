using FluentValidation;
using HMS.Modules.Identity.Contracts;

namespace HMS.Modules.Identity.Application.Validators;

/// <summary>
/// Malformed-request checks only (empty fields, no role chosen, unrecognized LoginType) — these
/// return 400, distinct from a credentials-didn't-match failure, which AuthenticationService
/// reports as a 401 Result failure. Matches CreateUserRequestValidator's split.
/// </summary>
internal class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        // ADR-213: the chosen role's id; the older LoginType is only checked when it's absent.
        RuleFor(x => x.RoleId)
            .NotEqual(Guid.Empty)
            .WithMessage("Choose who you are signing in as.")
            .When(x => x.RoleId is not null);
        RuleFor(x => x.LoginType)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Choose who you are signing in as.")
            .Must(LoginTypes.IsKnown)
            .WithMessage("Login type is not recognized.")
            .When(x => x.RoleId is null);
        RuleFor(x => x.Username).NotEmpty().WithMessage("Username is required.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Password is required.");
    }
}
