# Approval Engine

Approvals are persisted in `approvals.json` and bind a user, action type, target, payload hash, execution mode, expiration, and status. Approval is single-use and action-specific. A changed payload invalidates existing approval.

Before an approved action runs, the external action guard (`ExternalActionGuard`) checks that the approval is `APPROVED`, has not expired, is for the same action type, carries the same payload hash, and was granted in the execution mode the system is in now.

Resume changes have one more condition, which does not depend on the payload: the facts they name as evidence must be verified at that moment. A fact can lose its verification after the changes were proposed, and the changes are the same text as before, so the hash cannot show it. `ResumeEvidenceCheck` is therefore applied three times, and each time it refuses with HTTP 409 and names the evidence that is missing:

| When | Where | What is recorded |
|---|---|---|
| Approval is requested again (`POST /api/resumes/{id}/request-approval`) | `ResumeService.RequestApprovalAsync` | No new approval is created. |
| The user approves (`POST /api/approvals/{id}/approve`) | `ApprovalService.DecideAsync` | The approval stays `PENDING`; audit event `APPROVAL_BLOCKED`. A rejection is always recorded. |
| The approved changes are applied (`POST /api/approvals/{id}/execute`) | `ExecuteApprovedActionCommand` | Nothing is written and the approval stays `APPROVED`; audit event `EXECUTION_BLOCKED`. |

Once the fact is verified again, the same approval goes ahead. Changes stored by an earlier version, whose evidence names no fact, are held back in the same way until the application is prepared again.

In LIVE mode five action types can be executed: applying resume changes, generating a cover-letter document, creating a Gmail draft, sending an email, and submitting an application through the visible browser. Any other action type is rejected in LIVE mode. In DEMO and DRY_RUN modes, executing an approval records a receipt and has no external effect.

Execution is idempotent: repeating a request with the same idempotency key returns the first receipt.

Workflow states are listed in [architecture.md](architecture.md). Known gaps are listed in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md).
