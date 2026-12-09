using AppSec.Application.Common;
using AppSec.Domain;
using AppSec.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace AppSec.Application.Findings;

// Each triage action is its own command: the audit trail, validation and authorization
// can differ per action, and the API surface reads like the workflow.

public sealed record ValidateFindingCommand(int FindingId, string? Note) : IRequest;

public sealed record MarkFalsePositiveCommand(int FindingId, string Justification) : IRequest;

public sealed record AssignFindingCommand(int FindingId, int TeamId) : IRequest;

public sealed record StartRemediationCommand(int FindingId, string? Note) : IRequest;

public sealed record CloseFindingCommand(int FindingId, VerificationMethod Method, string Evidence) : IRequest;

public sealed record ReopenFindingCommand(int FindingId, string Reason) : IRequest;

public sealed class MarkFalsePositiveValidator : AbstractValidator<MarkFalsePositiveCommand>
{
    public MarkFalsePositiveValidator() =>
        RuleFor(c => c.Justification).NotEmpty().MinimumLength(Finding.MinJustificationLength)
            .WithMessage($"Explain why this is a false positive in at least {Finding.MinJustificationLength} characters, so another analyst can check it.")
            .MaximumLength(2000);
}

public sealed class CloseFindingValidator : AbstractValidator<CloseFindingCommand>
{
    public CloseFindingValidator()
    {
        RuleFor(c => c.Method).IsInEnum();
        RuleFor(c => c.Evidence).NotEmpty().MinimumLength(Finding.MinJustificationLength)
            .WithMessage($"Describe how the fix was verified in at least {Finding.MinJustificationLength} characters (rescan id, test, PR).")
            .MaximumLength(2000);
    }
}

public sealed class ReopenFindingValidator : AbstractValidator<ReopenFindingCommand>
{
    public ReopenFindingValidator() =>
        RuleFor(c => c.Reason).NotEmpty().MinimumLength(Finding.MinJustificationLength)
            .WithMessage($"Give the reason for reopening in at least {Finding.MinJustificationLength} characters.")
            .MaximumLength(2000);
}

public sealed class NoteValidator : AbstractValidator<ValidateFindingCommand>
{
    public NoteValidator() => RuleFor(c => c.Note).MaximumLength(2000);
}

public sealed class TriageCommandHandlers(IAppSecDbContext db, ICurrentUser user, TimeProvider clock) :
    IRequestHandler<ValidateFindingCommand>,
    IRequestHandler<MarkFalsePositiveCommand>,
    IRequestHandler<AssignFindingCommand>,
    IRequestHandler<StartRemediationCommand>,
    IRequestHandler<CloseFindingCommand>,
    IRequestHandler<ReopenFindingCommand>
{
    public Task Handle(ValidateFindingCommand c, CancellationToken ct) =>
        Apply(c.FindingId, (f, now) => f.Validate(user.Name, now, c.Note), ct);

    public Task Handle(MarkFalsePositiveCommand c, CancellationToken ct) =>
        Apply(c.FindingId, (f, now) => f.MarkFalsePositive(c.Justification, user.Name, now), ct);

    public async Task Handle(AssignFindingCommand c, CancellationToken ct)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == c.TeamId, ct)
                   ?? throw new NotFoundException("Team", c.TeamId);
        await Apply(c.FindingId, (f, now) => f.Assign(team, user.Name, now), ct);
    }

    public Task Handle(StartRemediationCommand c, CancellationToken ct) =>
        Apply(c.FindingId, (f, now) => f.StartRemediation(user.Name, now, c.Note), ct);

    public Task Handle(CloseFindingCommand c, CancellationToken ct) =>
        Apply(c.FindingId, (f, now) => f.Close(c.Method, c.Evidence, user.Name, now), ct);

    public Task Handle(ReopenFindingCommand c, CancellationToken ct) =>
        Apply(c.FindingId, (f, now) => f.Reopen(c.Reason, user.Name, now), ct);

    /// <summary>Load, let the domain enforce the rules, save once. One SaveChanges = one transaction.</summary>
    private async Task Apply(int findingId, Action<Finding, DateTimeOffset> action, CancellationToken ct)
    {
        var finding = await db.Findings.Include(f => f.History).FirstOrDefaultAsync(f => f.Id == findingId, ct)
                      ?? throw new NotFoundException("Finding", findingId);
        action(finding, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }
}
