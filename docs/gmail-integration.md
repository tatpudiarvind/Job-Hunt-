# Gmail Integration

The Google OAuth connection requests three scopes (`GoogleOAuthService.cs`):

- `gmail.compose`: create drafts and send messages through the connected Gmail account
- `gmail.readonly`: read messages and labels
- `userinfo.email`: show which account is connected

It does not request Google Drive, Calendar or Contacts permissions.

Drafts are created and messages are sent only when an approved action is executed in LIVE mode. The read scope backs four API endpoints under `/api/integrations/gmail` (`labels`, `messages`, `messages/search` and `messages/{messageId}`); no screen in the web app calls them.

Whether to keep the read scope before a feature needs it is an open decision: see [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risk R9 and decision D4. Refresh tokens are encrypted locally using ASP.NET Core Data Protection before they are persisted.