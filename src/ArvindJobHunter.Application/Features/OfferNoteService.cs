using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>A note that cannot be saved, with the reason for each field.</summary>
public sealed class OfferNoteInvalidException(IReadOnlyDictionary<string, string[]> problems)
    : Exception(string.Join(" ", problems.Values.SelectMany(messages => messages)))
{
    public IReadOnlyDictionary<string, string[]> Problems { get; } = problems;
}

/// <summary>
/// The notes of an offer, saved and deleted as the user enters them. The audit records and the log name the fields
/// that were filled in, never an amount. Saving a note does not move the application: the user moves it to OFFER.
/// </summary>
public sealed class OfferNoteService(
    IRepository<OfferNote> offers,
    IRepository<JobApplication> applications,
    AuditService audit,
    ILogger<OfferNoteService> logger,
    TimeProvider? clock = null)
{
    /// <summary>The notes of the applications still on file, the most recently saved first.</summary>
    public async Task<IReadOnlyList<OfferNote>> ListAsync(CancellationToken cancellationToken)
    {
        var onFile = (await applications.ListAsync(cancellationToken)).Select(application => application.Id).ToHashSet();
        return (await offers.ListAsync(cancellationToken)).Where(note => onFile.Contains(note.ApplicationId)).OrderByDescending(note => note.UpdatedAt).ToList();
    }

    /// <summary>The note of an application on file, or null.</summary>
    public async Task<OfferNote?> GetAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await applications.GetAsync(applicationId, cancellationToken) is null ? null : await offers.GetAsync(applicationId, cancellationToken);

    /// <summary>Saves the note of an application as entered; null when there is no such application.</summary>
    /// <exception cref="OfferNoteInvalidException">The note breaks a rule of <see cref="OfferNote.Problems"/>.</exception>
    public async Task<OfferNote?> SaveAsync(Guid applicationId, OfferNoteRequest request, Guid userId, CancellationToken cancellationToken)
    {
        var application = await applications.GetAsync(applicationId, cancellationToken);
        if (application is null) return null;
        var entered = OfferNote.Entered(applicationId, application.JobId, request.BasePay, request.Currency, request.PayPeriod, request.Bonus, request.Equity,
            request.Location, request.WorkMode, request.StartDate, request.RespondBy, request.Benefits, request.Notes, (clock ?? TimeProvider.System).GetUtcNow());
        if (entered.Problems() is { Count: > 0 } problems) throw new OfferNoteInvalidException(problems);

        var existing = await offers.GetAsync(applicationId, cancellationToken);
        var note = existing is null ? entered : entered with { CreatedAt = existing.CreatedAt };
        await offers.UpsertAsync(note, cancellationToken);
        var fields = note.FieldsEntered();
        await audit.RecordAsync(userId, "OFFER_NOTE_SAVED", nameof(JobApplication), applicationId.ToString(), existing is null ? "CREATED" : "UPDATED",
            $"Fields noted: {string.Join(", ", fields)}.", cancellationToken);
        logger.LogInformation("Offer note saved for application {ApplicationId}: {FieldCount} field(s) noted", applicationId, fields.Count);
        return note;
    }

    /// <summary>Deletes the note of an application; false when it has none.</summary>
    public async Task<bool> DeleteAsync(Guid applicationId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await offers.DeleteAsync(applicationId, cancellationToken)) return false;
        await audit.RecordAsync(userId, "OFFER_NOTE_DELETED", nameof(JobApplication), applicationId.ToString(), "DELETED", null, cancellationToken);
        logger.LogInformation("Offer note deleted for application {ApplicationId}", applicationId);
        return true;
    }
}
