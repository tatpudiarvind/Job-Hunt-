# Approval Engine

Approvals are persisted in `approvals.json` and bind a user, action type, target, payload hash, execution mode, expiration, and status. Approval is single-use and action-specific. A changed payload invalidates existing approval.

Before an approved action runs, the external action guard (`ExternalActionGuard`) checks that the approval is `APPROVED`, has not expired, is for the same action type, carries the same payload hash, and was granted in the execution mode the system is in now.

In LIVE mode five action types can be executed: applying resume changes, generating a cover-letter document, creating a Gmail draft, sending an email, and submitting an application through the visible browser. Any other action type is rejected in LIVE mode. In DEMO and DRY_RUN modes, executing an approval records a receipt and has no external effect.

Execution is idempotent: repeating a request with the same idempotency key returns the first receipt.

Workflow states are listed in [architecture.md](architecture.md). Known gaps are listed in [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md).
