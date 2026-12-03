import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApiService } from './api.service';
import { environment } from '../../environments/environment';

describe('ApiService', () => {
  let api: ApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requestEmailApproval sends the required send flag (approval to send by default)', async () => {
    const pending = api.requestEmailApproval('draft-1');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/emails/draft-1/request-approval?send=true`);
    expect(req.request.method).toBe('POST');
    req.flush({ id: 'approval-1', actionType: 'SEND_EMAIL' });
    expect((await pending).actionType).toBe('SEND_EMAIL');
  });

  it('requestEmailApproval can ask for a Gmail draft instead', async () => {
    const pending = api.requestEmailApproval('draft-1', false);
    http.expectOne(`${environment.apiBaseUrl}/api/emails/draft-1/request-approval?send=false`).flush({ id: 'approval-2', actionType: 'CREATE_EMAIL_DRAFT' });
    expect((await pending).actionType).toBe('CREATE_EMAIL_DRAFT');
  });

  it('previewResumeImport asks for a preview without sending any selection', async () => {
    const pending = api.previewResumeImport();
    const req = http.expectOne(`${environment.apiBaseUrl}/api/candidate-profile/import/preview`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({ previewId: 'preview-1', items: [] });
    expect((await pending).previewId).toBe('preview-1');
  });

  it('previewResumeImport can ask for the resume to be read on this computer', async () => {
    const pending = api.previewResumeImport(true);
    const req = http.expectOne(`${environment.apiBaseUrl}/api/candidate-profile/import/preview?builtInRulesOnly=true`);
    expect(req.request.method).toBe('POST');
    req.flush({ previewId: 'preview-2', items: [] });
    expect((await pending).previewId).toBe('preview-2');
  });

  it('confirmResumeImport sends exactly the selection it was given', async () => {
    const selection = { previewId: 'preview-1', acceptedItemIds: ['i1'], replaceValueItemIds: [], acceptedProfileFields: ['NAME', 'CURRENT_ROLE'], acceptLinkedInUrl: false };
    const pending = api.confirmResumeImport(selection);
    const req = http.expectOne(`${environment.apiBaseUrl}/api/candidate-profile/import/confirm`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(selection);
    req.flush({ created: [{ id: 'fact-1', isVerified: false }], sourceAdded: [], valueReplaced: [], updatedProfileFields: ['NAME', 'CURRENT_ROLE'], linkedInUrlAccepted: false, skipped: [] });
    expect((await pending).created[0].isVerified).toBe(false);
  });

  it('jobs asks for every job: which ones to show is the page\'s filter, not the request\'s', async () => {
    const pending = api.jobs();
    const req = http.expectOne(`${environment.apiBaseUrl}/api/jobs`);
    expect(req.request.method).toBe('GET');
    req.flush([{ id: 'job-1' }]);
    expect((await pending).length).toBe(1);
  });

  it('updateJobScore asks for the score of one job to be worked out again, and sends nothing with it', async () => {
    const pending = api.updateJobScore('job-1');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/jobs/job-1/score`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({ job: { id: 'job-1' }, run: { id: 'run-1' } });
    expect((await pending).job.id).toBe('job-1');
  });

  it('discoverJobs leaves it to the API which sources it asks again, and asks for all of them anew only when told to', async () => {
    const usual = api.discoverJobs(20);
    const first = http.expectOne(`${environment.apiBaseUrl}/api/jobs/discover`);
    expect(first.request.method).toBe('POST');
    expect(first.request.body).toEqual({ maxResults: 20 });
    first.flush({ jobs: [], sourceStatuses: [] });
    await usual;

    const again = api.discoverJobs(20, true);
    const second = http.expectOne(`${environment.apiBaseUrl}/api/jobs/discover`);
    expect(second.request.body).toEqual({ maxResults: 20, askAgain: true });
    second.flush({ jobs: [], sourceStatuses: [] });
    await again;
  });

  it('setJobSponsorship sends the user\'s status and note, and nulls to go back to what the posting says', async () => {
    const corrected = api.setJobSponsorship('job-1', 'EXPLICITLY_AVAILABLE', 'Confirmed by the recruiter.');
    const first = http.expectOne(`${environment.apiBaseUrl}/api/jobs/job-1/sponsorship`);
    expect(first.request.method).toBe('PUT');
    expect(first.request.body).toEqual({ status: 'EXPLICITLY_AVAILABLE', note: 'Confirmed by the recruiter.' });
    first.flush({ id: 'job-1' });
    await corrected;

    const takenBack = api.setJobSponsorship('job-1', null, null);
    const second = http.expectOne(`${environment.apiBaseUrl}/api/jobs/job-1/sponsorship`);
    expect(second.request.body).toEqual({ status: null, note: null });
    second.flush({ id: 'job-1' });
    await takenBack;
  });

  it('dismissJob sends a reason with its note only when one was chosen, and setClosingReason sends nulls to clear one', async () => {
    const bodies: unknown[] = [];
    for (const reason of [{ code: 'PAY', note: 'Below my range.' }, { code: null, note: 'A note without a reason' }, null]) {
      const dismissed = api.dismissJob('job-1', reason);
      const req = http.expectOne(`${environment.apiBaseUrl}/api/jobs/job-1/dismiss`);
      bodies.push(req.request.body);
      req.flush({ id: 'job-1' });
      await dismissed;
    }
    expect(bodies).toEqual([{ reasonCode: 'PAY', note: 'Below my range.' }, {}, {}]);

    const cleared = api.setClosingReason('app-1', null, null);
    const req = http.expectOne(`${environment.apiBaseUrl}/api/applications/app-1/closing-reason`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ reasonCode: null, note: null });
    req.flush({ id: 'app-1' });
    await cleared;
  });
});
