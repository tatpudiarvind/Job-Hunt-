# Approval Engine

Approvals are persisted in `approvals.json` and bind a user, action type, target, payload hash, execution mode, expiration, and status. Approval is single-use and action-specific. A changed payload invalidates existing approval.

Before an approved action runs, the external action guard (`ExternalActionGuard`) checks that the approval is `APPROVED`, has not expired, is for the same action type, carries the same payload hash, and was granted in the execution mode the system is in now.

Resume changes have more conditions. The payload of a resume approval is the changes the user accepted, so accepting or rejecting a change after approval was asked for changes the payload: the approval is withdrawn (`INVALIDATED`), and the application steps back from `AWAITING_APPROVAL` to `RESUME_PREPARED`. A change waits for the user's decision when it is proposed; approval is asked for (`POST /api/resumes/{id}/request-approval`) only when at least one change is accepted, and the approval's summary lists the changes it covers. A version stored by an earlier version of the app has no decisions: its changes count as accepted, and its payload, and so its hash, is what it was.

The facts the accepted changes name as evidence must also be verified at that moment, and each change may state only what those facts and the text it replaces state (`ClaimEvidence`). A fact can lose its verification after the changes were proposed, and the changes are the same text as before, so the hash cannot show it. `ResumeEvidenceCheck` is therefore applied each time a change moves towards the resume, and each time it refuses with HTTP 409 and names the evidence that is missing or what a change states that its facts do not:

| When | Where | What is recorded |
|---|---|---|
| The user accepts a change (`POST /api/resumes/{id}/changes/{changeId}/decision`) | `ResumeService.DecideAsync` | The change stays undecided or rejected. A rejection is always recorded. |
| Approval is requested (`POST /api/resumes/{id}/request-approval`) | `ResumeService.RequestApprovalAsync` | No new approval is created. |
| The user approves (`POST /api/approvals/{id}/approve`) | `ApprovalService.DecideAsync` | The approval stays `PENDING`; audit event `APPROVAL_BLOCKED`. A rejection is always recorded. |
| The approved changes are applied (`POST /api/approvals/{id}/execute`) | `ExecuteApprovedActionCommand` | Nothing is written and the approval stays `APPROVED`; audit event `EXECUTION_BLOCKED`. Only the accepted changes are ever written. |

Once the fact is verified again, the same approval goes ahead. Changes stored by an earlier version, whose evidence names no fact or whose text states what its facts do not, are held back in the same way; they can be rejected, or the application prepared again.

In LIVE mode five action types can be executed: applying resume changes, generating a cover-letter document, creating a Gmail draft, sending an email, and submitting an application through the visible browser. Any other action type is rejected in LIVE mode. In DEMO and DRY_RUN modes, executing an approval records a receipt and has no external effect.

Execution is idempotent: repeating a request with the same idempotency key returns the first receipt.

Workflow states are listed in [architecture.md](architecture.md). Known gaps are listed in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md).
