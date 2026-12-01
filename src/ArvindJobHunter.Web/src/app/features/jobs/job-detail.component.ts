import { Component, Input, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TabsModule } from 'primeng/tabs';
import { AccordionModule } from 'primeng/accordion';
import { SelectModule } from 'primeng/select';
import { ApiService } from '../../core/api.service';
import { CountryProfile, EmailDraft, hasScore, Job, JobApplication, JobFitBreakdown, JobMatch, noLongerListed, AtsEstimate, ResumeChange, ResumeChangeDecision, ResumeReview, ResumeVersion, SponsorshipStatus } from '../../core/models';
import { describePrepared } from './prepared-result';
import { approvalScope, DecisionCounts, decisionCounts, decisionLabel, isAccepted } from './resume-decisions';
import { AtsEstimateComponent } from './ats-estimate.component';
import { ResumeReviewComponent } from './resume-review.component';
import { ApplicationTimelineComponent } from '../applications/application-timeline.component';
import { SPONSORSHIP_CAVEAT, SPONSORSHIP_STATUSES, SponsorshipDisplay, sponsorshipDisplay, sponsorshipOf } from './sponsorship';
import { describeError } from '../../core/auth.interceptor';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { LlmNoticeComponent } from '../../shared/llm-notice.component';
import { NotifyService } from '../../shared/notify.service';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TooltipModule } from 'primeng/tooltip';
import { ProgressBarModule } from 'primeng/progressbar';

/** How a resume change names a candidate fact as its evidence: this prefix, then the fact's name. */
const FACT_REFERENCE = 'CandidateFact:';

@Component({
  selector: 'app-job-detail',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TooltipModule, ProgressBarModule, FormsModule, RouterLink, DatePipe, TabsModule, AccordionModule, SelectModule, StatusChipComponent, LoadingSkeletonComponent, LlmNoticeComponent, AtsEstimateComponent, ResumeReviewComponent,
    ApplicationTimelineComponent],
  template: `
    <div class="page">
      <a pButton text routerLink="/jobs" class="back"><span class="material-symbols-rounded">arrow_back</span>Jobs</a>
      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      @if (job(); as j) {
        <section class="card hero">
          <div class="identity">
            <div class="row"><h1>{{ j.title }}</h1><app-status-chip [status]="j.status" /></div>
            <p class="muted">{{ j.company }}@if (j.location) { · {{ j.location }}} · {{ j.source }}@if (j.url) { · <a [href]="j.url" target="_blank" rel="noopener noreferrer external">posting <span class="material-symbols-rounded">open_in_new</span></a>}</p>
            @if (j.postedAt || j.lastSeenAt) {
              <p class="muted small" data-testid="listing">@if (j.postedAt) {Posted {{ j.postedAt | date:'mediumDate' }}. }@if (j.lastSeenAt) {Last listed at {{ j.source }} on {{ j.lastSeenAt | date:'mediumDate' }}.}</p>
            }
            @if (application(); as app) { <div class="row small"><span class="muted">Application:</span><app-status-chip [status]="app.status" /><a routerLink="/applications" class="small">manage</a></div> }
          </div>
          @if (j.match; as m) {
            @if (scored(m)) {
              <div class="score-card" [class.low]="m.score < 60" data-testid="score-card">
                <b>{{ m.score }}%</b><span>fit</span>
              </div>
            } @else {
              <div class="score-card none" data-testid="score-card">
                <b aria-hidden="true">—</b><span>no score</span>
              </div>
            }
          }
        </section>

        @if (gone(j)) {
          <div class="alert warn" data-testid="no-longer-listed" role="status"><span class="material-symbols-rounded" aria-hidden="true">event_busy</span>
            <span>When {{ j.source }} was last read, on {{ j.lastCheckedAt | date:'mediumDate' }}, it no longer listed this posting. The role may be filled or the posting withdrawn. The job stays here; the posting is the place to check.</span>
          </div>
        }

        <section class="card">
          <div class="row actions">
            <button pButton [disabled]="busy()" (click)="analyze()"><span class="material-symbols-rounded">query_stats</span>{{ j.analysis ? 'Re-analyze' : 'Analyze & match' }}</button>
            <button pButton outlined [disabled]="busy() || !j.analysis" pTooltip="Proposes tailored resume changes and a cover letter. Nothing is written until approved." (click)="prepare()"><span class="material-symbols-rounded">description</span>Prepare application</button>
            <a pButton outlined [routerLink]="['/jobs', j.id, 'interview-prep']"><span class="material-symbols-rounded">school</span>Interview prep</a>
            <span class="grow"></span>
            <div class="field">
              <label class="field-label" for="f-recipient">Recruiter email</label>
              <input id="f-recipient" pInputText name="recipient" [(ngModel)]="recipient" placeholder="recruiter@company.com" type="email" />
            </div>
            <button pButton outlined [disabled]="busy() || !recipient" (click)="draftRecruiter()"><span class="material-symbols-rounded">edit_note</span>Draft email</button>
          </div>
          <app-llm-notice />
          <div class="row actions">
            @if (j.recruiter; as c) {
              <span class="small">Recorded contact: <strong>{{ c.status }}</strong>@if (c.email) { · {{ c.email }} } @if (c.source) { · from {{ c.source }} }</span>
            } @else { <span class="small muted">No recruiter contact recorded. Contacts are never guessed — add one you found yourself.</span> }
            <span class="grow"></span>
            <div class="field">
              <label class="field-label" for="f-contactSource">Where you found it</label>
              <input id="f-contactSource" pInputText name="contactSource" [(ngModel)]="contactSource" placeholder="e.g. careers page, LinkedIn post" />
            </div>
            <button pButton outlined [disabled]="busy() || !recipient || !contactSource" (click)="saveContact('USER_PROVIDED')"><span class="material-symbols-rounded">contact_mail</span>Save contact</button>
            <button pButton text [disabled]="busy()" (click)="saveContact('NOT_FOUND')">Not found</button>
          </div>
        </section>

        <!-- What the posting says about visa sponsorship, with the sentence it rests on, and the user's own status in its place. -->
        <section class="card" data-testid="sponsorship-card">
          <div class="row actions">
            <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">badge</span>Visa sponsorship</div>
            <span [class]="'chip ' + sponsorship(j).chip" data-testid="sponsorship-status"><span class="material-symbols-rounded" aria-hidden="true">{{ sponsorship(j).icon }}</span>{{ sponsorship(j).label }}</span>
          </div>
          @if (j.sponsorship; as s) {
            @if (s.correction; as c) {
              <p class="small" data-testid="sponsorship-origin">You set this status on {{ c.correctedAt | date:'mediumDate' }}@if (c.note) {: “{{ c.note }}”}. The posting was read as: <strong>{{ display(c.readFromPosting).label.toLowerCase() }}</strong>.</p>
            } @else {
              <p class="small" data-testid="sponsorship-origin">{{ sponsorship(j).meaning }} Read from the stored posting text on {{ s.checkedAt | date:'mediumDate' }}.</p>
            }
            @if (s.snippet) {
              <blockquote class="quote" data-testid="sponsorship-snippet">“{{ s.snippet }}”@if (s.sourceUrl) { <a [href]="s.sourceUrl" target="_blank" rel="noopener noreferrer external" class="small">posting <span class="material-symbols-rounded" aria-hidden="true">open_in_new</span></a> }</blockquote>
            }
            @if (s.conflictingSnippet) {
              <div class="alert warn" data-testid="sponsorship-conflict"><span class="material-symbols-rounded" aria-hidden="true">warning</span><span>Another sentence of the posting reads as an offer: “{{ s.conflictingSnippet }}” A refusal counts for more than an offer, so check the posting.</span></div>
            }
            @if (s.relocationSnippet) {
              <p class="small muted" data-testid="sponsorship-relocation">About relocation, which is not sponsorship: “{{ s.relocationSnippet }}”</p>
            }
          }
          <p class="small muted" data-testid="sponsorship-caveat">{{ caveat }} The status is read by fixed rules from English text and can be wrong. Set your own when you know better; it stays when the posting is read again.</p>
          <div class="row actions">
            <div class="field status-field">
              <label class="field-label" for="sponsorship-choice">Your status</label>
              <p-select inputId="sponsorship-choice" name="sponsorshipChoice" [(ngModel)]="sponsorshipChoice" [options]="sponsorshipStatusOptions" optionLabel="label" optionValue="value" appendTo="body" placeholder="Choose a status" />
            </div>
            <div class="field grow">
              <label class="field-label" for="f-sponsorshipNote">How you know (optional)</label>
              <input id="f-sponsorshipNote" pInputText name="sponsorshipNote" [(ngModel)]="sponsorshipNote" maxlength="300" placeholder="e.g. the recruiter confirmed it by email" />
            </div>
            <button pButton outlined type="button" data-testid="save-sponsorship" [disabled]="busy() || !sponsorshipChoice" (click)="saveSponsorship()"><span class="material-symbols-rounded" aria-hidden="true">edit</span>Save my status</button>
            @if (j.sponsorship?.correction) { <button pButton text type="button" data-testid="clear-sponsorship" [disabled]="busy()" (click)="clearSponsorship()">Use what the posting says</button> }
          </div>
        </section>

        @if (country(); as c) {
          <section class="card">
            <div class="row actions">
              <div class="card-title"><span class="material-symbols-rounded">public</span>{{ c.code === 'XX' ? 'Country not detected' : c.name + ' conventions' }}</div>
              <span class="grow"></span>
              <div class="field country">
                <label class="field-label" for="job-country">Country</label>
                <p-select inputId="job-country" name="country" [ngModel]="j.countryCode ?? ''" (ngModelChange)="setCountry($event)" [options]="countrySelectOptions" optionLabel="name" optionValue="code" appendTo="body" />
              </div>
            </div>
            <div class="chips">
              <span class="chip primary">{{ c.documentName }}</span>
              <span class="chip">max {{ c.maxPages }} page(s)</span>
              <span class="chip">{{ c.spelling }} spelling</span>
              @for (s of c.requiredSections; track s) { <span class="chip">{{ s }}</span> }
            </div>
            <ul class="list mt">@for (n of c.notes; track n) { <li class="small">{{ n }}</li> }</ul>
            @if (c.optionalDetails?.length) {
              <h4 class="mt" id="optional-details-heading">Personal details</h4>
              <ul class="list" aria-labelledby="optional-details-heading" data-testid="optional-details">
                @for (d of c.optionalDetails; track d.key) { <li class="small"><strong>{{ d.label }}</strong>: {{ d.custom }}</li> }
              </ul>
              <p class="small muted mt">Each is your choice, and the app never adds one. Choose the ones your resume carries under <a routerLink="/settings">Settings</a>.</p>
            }
          </section>
        }

        <!-- Above the tabs, so that it is seen whichever tab is open when "Prepare application" finishes. -->
        @if (prepareNotes().length) {
          <div class="alert info" data-testid="prepare-notes" role="status"><span class="material-symbols-rounded">info</span><div>@for (n of prepareNotes(); track n) { <p class="small">{{ n }}</p> }</div></div>
        }

        <p-tabs value="analysis" (valueChange)="tab.set($event)">
          <p-tablist>
            <p-tab value="analysis">Analysis &amp; match</p-tab>
            <p-tab value="resume">Resume &amp; emails</p-tab>
            <p-tab value="description">Description</p-tab>
            @if (application()) { <p-tab value="history">History</p-tab> }
          </p-tablist>
          <p-tabpanels>
          <p-tabpanel value="analysis">
            <div class="stack">
            <div class="grid-2">
              <section class="card">
                <div class="card-title"><span class="material-symbols-rounded">analytics</span>Analysis</div>
                @if (j.analysis; as a) {
                  <p class="pre">{{ a.summary }}</p>
                  <p class="muted small mt">Seniority: {{ a.seniorityLevel }}</p>
                  <h4 class="mt">Required skills</h4>
                  <div class="chips">@for (s of a.requiredSkills; track s) { <span class="chip primary">{{ s }}</span> }</div>
                  <h4 class="mt">Nice to have</h4>
                  <div class="chips">@for (s of a.niceToHaveSkills; track s) { <span class="chip">{{ s }}</span> } @empty { <span class="muted small">none listed</span> }</div>
                  @if (a.responsibilities.length) {
                    <h4 class="mt">Responsibilities</h4>
                    <ul class="list">@for (r of a.responsibilities; track r) { <li>{{ r }}</li> }</ul>
                  }
                } @else { <div class="empty"><span class="material-symbols-rounded">query_stats</span>Not analyzed yet. Click “Analyze &amp; match”.</div> }
              </section>
              <section class="card">
                <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">verified</span>Fit against your verified facts</div>
                @if (j.match; as m) {
                  <p class="pre">{{ m.reason }}</p>
                  @if (m.fit; as fit) {
                    <h4 class="mt" id="fit-heading">Why this score?</h4>
                    <p class="small" data-testid="fit-sum">
                      @if (fit.evaluatedWeight > 0) { {{ m.score }}% is the share of the points that could be evaluated: {{ earned(fit) }} of {{ fit.evaluatedWeight }}. }
                      @else { Nothing could be evaluated, so there is no score. }
                      A part that could not be evaluated counts neither for nor against the job.
                    </p>
                    <table class="fit" aria-labelledby="fit-heading" data-testid="fit-breakdown">
                      <thead><tr><th scope="col">Part</th><th scope="col" class="points">Points</th><th scope="col">What it rests on</th></tr></thead>
                      <tbody>
                        @for (part of fit.components; track part.key) {
                          <tr [class.left-out]="part.points === null" [attr.data-part]="part.key">
                            <th scope="row">{{ part.label }}</th>
                            <td class="points">@if (part.points === null) { not evaluated } @else { {{ part.points }} of {{ part.weight }} }</td>
                            <td>
                              {{ part.detail }}
                              @if (part.matched.length) { <div class="chips">@for (s of part.matched; track s) { <span class="chip success">{{ s }}</span> }</div> }
                              @if (part.missing.length) { <div class="chips"><span class="visually-hidden">Not covered:</span>@for (s of part.missing; track s) { <span class="chip danger">{{ s }}</span> }</div> }
                            </td>
                          </tr>
                        }
                      </tbody>
                    </table>
                    @for (w of fit.warnings; track w) { <p class="small fit-warning" data-testid="fit-warning"><span class="material-symbols-rounded" aria-hidden="true">info</span><span>{{ w }}</span></p> }
                    <p class="muted small mt" data-testid="fit-rules">Worked out by fixed rules (version {{ fit.rulesVersion }}) on {{ m.matchedAt | date:'medium' }}, from the analysis beside it, your verified skills and your job search preferences as they were then. No AI model gives the score; the skills it compares yours with are the ones the analysis read in the posting, so check them there.</p>
                    <div class="row update-score">
                      <button pButton outlined size="small" type="button" [disabled]="busy()" (click)="updateScore()" data-testid="update-score"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>Update score</button>
                      <span class="muted small">After you change your verified skills, your preferences, the country of this job or your own sponsorship status, this works the score out again from the same analysis. Nothing is sent to an AI provider.</span>
                    </div>
                  } @else {
                    <h4 class="mt">Matched</h4>
                    <div class="chips">@for (s of m.matchedSkills; track s) { <span class="chip success">{{ s }}</span> } @empty { <span class="muted small">none</span> }</div>
                    <h4 class="mt">Missing</h4>
                    <div class="chips">@for (s of m.missingSkills; track s) { <span class="chip danger">{{ s }}</span> } @empty { <span class="muted small">none</span> }</div>
                    <p class="muted small mt" data-testid="fit-legacy">This score comes from an earlier version of the app ({{ m.matchedAt | date:'medium' }}). How it was worked out is not recorded, so it has no breakdown.</p>
                    <div class="row update-score">
                      <button pButton outlined size="small" type="button" [disabled]="busy() || !j.analysis" (click)="updateScore()" data-testid="update-score"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>Update score</button>
                      <span class="muted small">This works the score out by fixed rules from the analysis beside it, and shows what it rests on. Nothing is sent to an AI provider.</span>
                    </div>
                  }
                } @else { <div class="empty"><span class="material-symbols-rounded" aria-hidden="true">rule</span>The fit score appears after analysis.</div> }
              </section>
            </div>
            <!-- An estimate by fixed rules of how much of the posting's wording the master resume covers. Read on this computer. -->
            <section class="card" data-testid="ats-card">
              <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">manage_search</span>Keyword estimate<span class="grow"></span>
                <button pButton outlined size="small" type="button" data-testid="estimate" [disabled]="busy() || !j.analysis" (click)="loadEstimate()"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>{{ estimate() ? 'Estimate again' : 'Estimate my resume' }}</button>
              </div>
              @if (estimateProblem()) { <p class="small" data-testid="estimate-problem">{{ estimateProblem() }}</p> }
              @if (estimate(); as e) { <app-ats-estimate [estimate]="e" /> }
              @else if (!estimateProblem()) {
                <p class="small muted">{{ j.analysis ? 'Compares the master resume for this job with the skills the analysis read in the posting, by fixed rules on this computer. Nothing is sent anywhere.' : 'Analyze the job first: the estimate compares your resume with the skills the analysis reads in the posting.' }}</p>
              }
            </section>
            </div>
          </p-tabpanel>

          <p-tabpanel value="resume">
            <div class="stack">
              @for (r of resumes(); track r.id) {
                <section class="card">
                  <div class="card-title wraps"><span class="material-symbols-rounded">description</span>Proposed resume changes<span class="grow"></span><button pButton outlined type="button" data-testid="compare" [attr.aria-expanded]="!!reviews()[r.id]" [disabled]="busy()" (click)="toggleReview(r)"><span class="material-symbols-rounded" aria-hidden="true">compare</span>{{ reviews()[r.id] ? 'Hide comparison' : 'Compare with master' }}</button><button pButton outlined type="button" [disabled]="busy()" (click)="previewResume(r)"><span class="material-symbols-rounded">preview</span>Preview resume</button><app-status-chip [status]="r.status" /></div>
                  @if (r.status !== 'GENERATED') {
                    <div class="row actions mt">
                      <span class="small">Template:</span>
                      <button pButton text type="button" [class.primary]="r.template !== 'CountryTemplate'" [disabled]="busy() || r.template !== 'CountryTemplate'" (click)="setTemplate(r, 'KeepMasterTemplate')">Keep my template</button>
                      <button pButton text type="button" [disabled]="busy() || r.template === 'CountryTemplate' || !r.countryCode" (click)="setTemplate(r, 'CountryTemplate')">Use {{ r.countryCode ?? 'country' }} template</button>
                      <span class="small muted">Changing it cancels any pending approval.</span>
                    </div>
                  }
                  <!-- Each change waits for the user's decision; only the accepted ones are put up for approval and written. -->
                  <div class="decision-bar mt" data-testid="decision-summary">
                    <p class="small counts"><strong>{{ counts(r).accepted }}</strong> accepted<span aria-hidden="true"> · </span><strong>{{ counts(r).rejected }}</strong> rejected<span aria-hidden="true"> · </span><strong>{{ counts(r).undecided }}</strong> to decide</p>
                    @if (r.status !== 'GENERATED') {
                      @if (counts(r).undecided > 1) {
                        <button pButton outlined size="small" type="button" data-testid="accept-all" [disabled]="busy()" (click)="acceptAll(r)">Accept the {{ counts(r).undecided }} undecided</button>
                      }
                      <button pButton size="small" type="button" data-testid="request-approval" [disabled]="busy() || counts(r).accepted === 0" (click)="requestApproval(r)"><span class="material-symbols-rounded" aria-hidden="true">fact_check</span>{{ r.approvalId ? 'Ask for approval again' : 'Ask for approval' }}</button>
                    }
                  </div>
                  <p class="small muted" data-testid="approval-scope">{{ scope(r) }}@if (r.status !== 'GENERATED') { Nothing is written until the approval is executed.}</p>
                  @if (r.approvalId) { <div class="alert info"><span class="material-symbols-rounded">fact_check</span><span>Approval asked for — review and execute it under <a routerLink="/approvals">Approvals</a>. The .docx is written only after execution. Changing a decision withdraws it.</span></div> }
                  @if (r.status === 'PROPOSED' && evidenceWithdrawn(r)) {
                    <div class="alert warn" data-testid="evidence-withdrawn"><span class="material-symbols-rounded">warning</span><span>Some of the evidence for these changes is not a verified fact now, so they cannot be approved or applied, and an undecided one cannot be accepted. Verify the fact again on the <a routerLink="/profile">Profile</a> page, reject the change, or choose “Prepare application” again.</span></div>
                  }
                  <p-accordion class="mt" [multiple]="true">
                    @for (c of r.changes; track c.id ?? $index) {
                      <p-accordion-panel [value]="$index">
                        <p-accordion-header><span class="panel-title">{{ c.section }}</span><span [class]="'chip decision ' + decisionTone(c)" data-testid="decision"> {{ label(c) }}</span></p-accordion-header><p-accordion-content>
                        <div class="diff" [class.rejected]="c.decision === 'REJECTED'">
                          <div class="before"><span class="label">Before</span><p class="pre">{{ c.oldText || '—' }}</p></div>
                          <div class="after"><span class="label">After</span><p class="pre">{{ c.newText }}</p></div>
                        </div>
                        <div class="chips mt"><span class="muted small">Evidence:</span>@for (e of c.evidence; track e) { <span class="chip" data-testid="evidence" [class.success]="isVerifiedNow(e) !== false" [class.danger]="isVerifiedNow(e) === false">{{ e }}@if (isVerifiedNow(e) === false) { · not verified now }</span> } @empty { <span class="chip danger" data-testid="evidence">none</span> }</div>
                        @if (r.status !== 'GENERATED' && c.id) {
                          <div class="decision-row mt" role="group" [attr.aria-label]="'Your decision on the change to ' + c.section">
                            <button pButton size="small" type="button" data-testid="accept" [outlined]="!accepted(c)" [disabled]="busy() || accepted(c)" (click)="decide(r, c, 'ACCEPTED')"><span class="material-symbols-rounded" aria-hidden="true">check</span>{{ accepted(c) ? 'Accepted' : 'Accept' }}</button>
                            <button pButton size="small" type="button" severity="secondary" data-testid="reject" [outlined]="c.decision !== 'REJECTED'" [disabled]="busy() || c.decision === 'REJECTED'" (click)="decide(r, c, 'REJECTED')"><span class="material-symbols-rounded" aria-hidden="true">close</span>{{ c.decision === 'REJECTED' ? 'Rejected' : 'Reject' }}</button>
                            @if (c.decision === 'ACCEPTED' || c.decision === 'REJECTED') {
                              <button pButton text size="small" type="button" data-testid="undo" [disabled]="busy()" (click)="decide(r, c, 'PROPOSED')"><span class="material-symbols-rounded" aria-hidden="true">undo</span>Undo</button>
                            }
                            @if (c.decidedAt) { <span class="small muted">{{ label(c) }} {{ c.decidedAt | date:'medium' }}</span> }
                            @else if (c.decision == null) { <span class="small muted">Proposed before changes had decisions, so it counts as accepted.</span> }
                          </div>
                        }
                      </p-accordion-content></p-accordion-panel>
                    }
                  </p-accordion>
                  @if (reviews()[r.id]; as review) { <app-resume-review [review]="review" /> }
                  @if (r.outputPath) { <p class="muted small mono mt">{{ r.outputPath }}</p> }
                </section>
              }
              @for (e of emails(); track e.id) {
                <section class="card">
                  <div class="card-title"><span class="material-symbols-rounded">mail</span>{{ e.kind.replace('_', ' ') }}<span class="grow"></span><app-status-chip [status]="e.status" /></div>
                  <p><b>{{ e.subject }}</b></p>
                  <p class="muted small">To: {{ e.to || '—' }}</p>
                  <p class="pre mt">{{ e.body }}</p>
                  <div class="row end mt"><a pButton text routerLink="/emails">Edit or request approval<span class="material-symbols-rounded">arrow_forward</span></a></div>
                </section>
              }
              @if (!resumes().length && !emails().length) {
                <div class="card empty"><span class="material-symbols-rounded">drafts</span>Nothing prepared yet. Use “Prepare application” or draft a recruiter email.</div>
              }
            </div>
          </p-tabpanel>

          <p-tabpanel value="description">
            <section class="card"><p class="pre">{{ j.description }}</p></section>
          </p-tabpanel>

          @if (application(); as app) {
            <p-tabpanel value="history">
              <section class="card">
                @if (tab() === 'history') { <app-application-timeline [applicationId]="app.id" [refreshKey]="app.updatedAt" /> }
              </section>
            </p-tabpanel>
          }
        </p-tabpanels>
        </p-tabs>
      } @else if (!error()) { <app-loading-skeleton variant="detail" [rows]="8" label="Loading job" /> }
    </div>
  `,
  styles: [`
    .back { justify-self: start; }
    .hero { display: flex; justify-content: space-between; gap: 1.5rem; align-items: center; }
    .identity { display: grid; gap: .5rem; }
    .identity h1 { font-size: 1.5rem; }
    .score-card { display: grid; justify-items: center; padding: .75rem 1.25rem; border-radius: 12px; background: var(--ajh-success-soft); color: var(--ajh-success); flex: none; }
    .score-card.low { background: var(--ajh-warn-soft); color: var(--ajh-warn); }
    .score-card.none { background: var(--ajh-surface-2, transparent); color: var(--ajh-muted); border: 1px solid var(--ajh-border); }
    .update-score { align-items: center; gap: .75rem; margin-top: .75rem; }
    .update-score .small { flex: 1 1 16rem; }
    .score-card b { font-size: 2rem; line-height: 1; }
    .score-card span { font-size: .75rem; text-transform: uppercase; letter-spacing: .05em; }
    .actions { align-items: center; }
    .recipient { width: min(100%, 280px); }
    .country { width: 220px; }
    .status-field { width: 240px; }
    .quote { margin: .5rem 0; padding: .6rem .85rem; background: var(--ajh-primary-soft); border-radius: 8px; line-height: 1.5; }
    .quote a { margin-left: .5rem; white-space: nowrap; }
    h4 { font-size: .85rem; text-transform: uppercase; letter-spacing: .05em; color: var(--ajh-muted); margin-bottom: .4rem; }
    .list { margin: 0; padding-left: 1.2rem; display: grid; gap: .35rem; line-height: 1.5; }
    .diff { display: grid; gap: 1rem; grid-template-columns: 1fr 1fr; }
    .diff .label { font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; font-weight: 600; color: var(--ajh-muted); }
    .diff .before p { color: var(--ajh-muted); text-decoration: line-through; text-decoration-color: rgba(192,57,43,.4); }
    .diff .after p { background: var(--ajh-success-soft); border-radius: 8px; padding: .5rem .75rem; }
    /* A rejected change: the resume keeps the text as it is. */
    .diff.rejected .before p { color: inherit; text-decoration: none; }
    .diff.rejected .after p { background: none; color: var(--ajh-muted); text-decoration: line-through; text-decoration-color: rgba(192,57,43,.4); padding: 0; }
    .decision-bar { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem .75rem; }
    .decision-bar .counts { margin: 0; flex: 1 1 14rem; }
    /* A title with several actions: on a narrow screen the actions go under the title instead of widening the page. */
    .card-title.wraps { flex-wrap: wrap; row-gap: .5rem; }
    /* One column never wider than the screen: the row of tabs scrolls by itself instead of widening every card. */
    .page { grid-template-columns: minmax(0, 1fr); }
    .decision-row { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem .75rem; }
    .chip.decision { margin-left: .6rem; }
    .fit { width: 100%; border-collapse: collapse; margin: .5rem 0 .75rem; font-size: .9rem; line-height: 1.45; }
    .fit th, .fit td { text-align: left; vertical-align: top; padding: .5rem .75rem .5rem 0; border-top: 1px solid var(--ajh-border); }
    .fit thead th { border-top: 0; font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; font-weight: 600; color: var(--ajh-muted); }
    .fit tbody th { font-weight: 600; white-space: nowrap; }
    .fit .points { white-space: nowrap; font-variant-numeric: tabular-nums; }
    .fit .left-out th, .fit .left-out td { color: var(--ajh-muted); font-weight: 400; }
    .fit .chips { margin-top: .35rem; }
    .fit-warning { display: flex; gap: .4rem; align-items: flex-start; margin: .25rem 0; }
    .fit-warning .material-symbols-rounded { font-size: 1.1rem; color: var(--ajh-warn); flex: none; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    @media (max-width: 720px) {
      .hero { flex-direction: column; align-items: flex-start; } .diff { grid-template-columns: 1fr; }
      /* The table becomes one block for each part, so that nothing has to be scrolled sideways. */
      .fit thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
      .fit tr { display: grid; grid-template-columns: 1fr auto; column-gap: .75rem; padding: .5rem 0; border-top: 1px solid var(--ajh-border); }
      .fit th, .fit td { border-top: 0; padding: 0; }
      .fit td:last-child { grid-column: 1 / -1; margin-top: .25rem; }
    }
  `]
})
export class JobDetailComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly job = signal<Job | null>(null);
  readonly application = signal<JobApplication | null>(null);
  /** The tab that is open; the History tab reads the timeline only once it is opened. */
  readonly tab = signal<string | number | undefined>('analysis');
  readonly resumes = signal<ResumeVersion[]>([]);
  readonly emails = signal<EmailDraft[]>([]);
  /** What the last "Prepare application" or recruiter email left out, and why; shown until the page is left. */
  readonly prepareNotes = signal<string[]>([]);
  /** The keyword estimate of the master resume, and why there is none when the API says so. */
  readonly estimate = signal<AtsEstimate | null>(null);
  readonly estimateProblem = signal('');
  /** The side-by-side comparisons that are open, by resume version. */
  readonly reviews = signal<Readonly<Record<string, ResumeReview>>>({});
  /** The names of the facts that are verified now, in lower case; null while they are not known. */
  readonly verifiedFacts = signal<ReadonlySet<string> | null>(null);
  readonly country = signal<CountryProfile | null>(null);
  readonly countryOptions = [
    { code: 'US', name: 'United States' }, { code: 'CA', name: 'Canada' }, { code: 'GB', name: 'United Kingdom' }, { code: 'IE', name: 'Ireland' },
    { code: 'DE', name: 'Germany' }, { code: 'NL', name: 'Netherlands' }, { code: 'AU', name: 'Australia' }, { code: 'NZ', name: 'New Zealand' },
    { code: 'AE', name: 'United Arab Emirates' }, { code: 'SG', name: 'Singapore' }, { code: 'IN', name: 'India' }
  ];
  readonly countrySelectOptions = [{ code: '', name: 'Auto-detect' }, ...this.countryOptions];
  readonly error = signal('');
  readonly busy = signal(false);
  recipient = '';
  contactSource = '';
  readonly caveat = SPONSORSHIP_CAVEAT;
  readonly sponsorshipStatusOptions = SPONSORSHIP_STATUSES.map(value => ({ value, label: sponsorshipDisplay(value).label }));
  sponsorshipChoice: SponsorshipStatus | null = null;
  sponsorshipNote = '';
  private jobId = '';

  @Input() set id(value: string) { this.jobId = value; void this.load(); }

  async load(): Promise<void> {
    try {
      const [job, apps, resumes, emails] = await Promise.all([this.api.job(this.jobId), this.api.applications(), this.api.resumes(), this.api.emails()]);
      this.job.set(job);
      this.application.set(apps.find(a => a.jobId === this.jobId) ?? null);
      this.resumes.set(resumes.filter(r => r.jobId === this.jobId));
      this.emails.set(emails.filter(e => e.jobId === this.jobId));
      this.country.set(await this.api.countryProfile(this.jobId));
      // Evidence is shown against the facts as they are now. When they cannot be read, it is shown without a verdict.
      const facts = await this.api.facts().catch(() => null);
      this.verifiedFacts.set(facts && new Set(facts.filter(f => f.isVerified).map(f => f.name.trim().toLowerCase())));
      await this.refreshReviews();
    } catch (e) { this.error.set(describeError(e)); }
  }

  /** An open comparison follows the decisions: it is read again with the page, and closed when its version is gone or cannot be read. */
  private async refreshReviews(): Promise<void> {
    const open = Object.keys(this.reviews());
    if (!open.length) return;
    const current = new Set(this.resumes().map(r => r.id));
    const entries = await Promise.all(open.filter(id => current.has(id)).map(async id => [id, await this.api.resumeReview(id).catch(() => null)] as const));
    this.reviews.set(Object.fromEntries(entries.filter((entry): entry is readonly [string, ResumeReview] => entry[1] !== null)));
  }

  /** Reads the keyword estimate of the master resume. A refusal of the API (no analysis, no master) is shown in the card, not as an error of the page. */
  loadEstimate(): Promise<void> {
    return this.run(async () => {
      try {
        this.estimate.set(await this.api.atsEstimate(this.jobId));
        this.estimateProblem.set('');
      } catch (e) {
        if (!(e instanceof HttpErrorResponse) || e.status !== 409) throw e;
        this.estimate.set(null);
        this.estimateProblem.set(describeError(e));
      }
    }, false);
  }

  toggleReview(resume: ResumeVersion): Promise<void> {
    if (this.reviews()[resume.id]) {
      const rest: Record<string, ResumeReview> = { ...this.reviews() };
      delete rest[resume.id];
      this.reviews.set(rest);
      return Promise.resolve();
    }
    return this.run(async () => {
      const review = await this.api.resumeReview(resume.id);
      this.reviews.set({ ...this.reviews(), [resume.id]: review });
    }, false, true);
  }

  /**
   * Whether the fact a change names as evidence is verified now; null while the facts are not known. A fact can be
   * withdrawn or reworded after the change was proposed, and the API then refuses to approve or apply the change.
   */
  isVerifiedNow(evidence: string): boolean | null {
    const verified = this.verifiedFacts();
    if (!verified) return null;
    return evidence.startsWith(FACT_REFERENCE) && verified.has(evidence.slice(FACT_REFERENCE.length).trim().toLowerCase());
  }

  evidenceWithdrawn(resume: ResumeVersion): boolean {
    // A rejected change is not approved or written, so its evidence no longer matters.
    return this.verifiedFacts() !== null && resume.changes.some(c => c.decision !== 'REJECTED' && (c.evidence.length === 0 || c.evidence.some(e => this.isVerifiedNow(e) === false)));
  }

  /** The points the evaluated parts of a fit score earned together. */
  earned(fit: JobFitBreakdown): number { return fit.components.reduce((sum, part) => sum + (part.points ?? 0), 0); }

  /** Whether the match has a score to show (see hasScore). */
  scored(match: JobMatch): boolean { return hasScore(match); }

  /** Whether the posting was gone from its source when the source was last read in full. */
  gone(job: Job): boolean { return noLongerListed(job); }

  analyze(): Promise<void> { return this.run(async () => { await this.api.analyzeJob(this.jobId); this.clearEstimate(); this.notify.success('Analysis and match complete.'); }); }
  /** An estimate made before a new analysis or another country compares with what no longer applies. */
  private clearEstimate(): void { this.estimate.set(null); this.estimateProblem.set(''); }
  /** Works the score out again from the stored analysis, with the facts and the preferences as they are now. */
  updateScore(): Promise<void> { return this.run(async () => { await this.api.updateJobScore(this.jobId); this.notify.success('The score was worked out again.'); }); }
  prepare(): Promise<void> {
    return this.run(async () => {
      const result = await this.api.prepareJob(this.jobId);
      this.prepareNotes.set(result.notes ?? []);
      this.notify.info(describePrepared(result));
    });
  }
  setCountry(code: string): Promise<void> {
    return this.run(async () => {
      await this.api.setJobCountry(this.jobId, code || null);
      this.clearEstimate();
      if (this.job()?.match) this.notify.info('The country is saved.' + this.scoreIsOlder());
    });
  }

  /**
   * What to say after a change that the fit score does not follow by itself: the score of a job that has one was
   * worked out before the change.
   */
  private scoreIsOlder(): string {
    return this.job()?.match ? ' The fit score was worked out before this change: choose \u201cUpdate score\u201d to have it count.' : '';
  }

  sponsorship(job: Job): SponsorshipDisplay { return sponsorshipDisplay(sponsorshipOf(job)); }
  display(status: SponsorshipStatus): SponsorshipDisplay { return sponsorshipDisplay(status); }

  /** Puts the user's own status in place of what was read from the posting. */
  saveSponsorship(): Promise<void> {
    const status = this.sponsorshipChoice;
    if (!status) return Promise.resolve();
    return this.run(async () => {
      await this.api.setJobSponsorship(this.jobId, status, this.sponsorshipNote.trim() || null);
      this.sponsorshipChoice = null;
      this.sponsorshipNote = '';
      this.notify.success('Your status is saved. It stays when the posting is read again.' + this.scoreIsOlder());
    });
  }

  clearSponsorship(): Promise<void> {
    return this.run(async () => {
      await this.api.setJobSponsorship(this.jobId, null, null);
      this.notify.info('The status is read from the posting again.' + this.scoreIsOlder());
    });
  }
  setTemplate(resume: ResumeVersion, template: string): Promise<void> {
    return this.run(async () => {
      await this.api.setResumeTemplate(resume.id, template);
      this.notify.info('Template changed. Request approval again before generating.');
    });
  }

  counts(resume: ResumeVersion): DecisionCounts { return decisionCounts(resume); }
  scope(resume: ResumeVersion): string { return approvalScope(resume); }
  label(change: ResumeChange): string { return decisionLabel(change); }
  accepted(change: ResumeChange): boolean { return isAccepted(change); }
  decisionTone(change: ResumeChange): string { return isAccepted(change) ? 'success' : change.decision === 'REJECTED' ? 'danger' : ''; }

  /**
   * Records the user's decision on one change. A change is accepted only while its evidence is verified and it states
   * nothing its facts do not; the API says why when it refuses. Deciding otherwise withdraws an approval asked for earlier.
   */
  decide(resume: ResumeVersion, change: ResumeChange, status: ResumeChangeDecision): Promise<void> {
    const changeId = change.id;
    if (!changeId) return Promise.resolve();
    return this.run(async () => {
      const updated = await this.api.decideResumeChange(resume.id, changeId, status);
      if (resume.approvalId && !updated.approvalId) this.notify.info('The approval asked for earlier covered other changes, so it was withdrawn. Ask for approval again when you are done.');
    }, true, true);
  }

  /** Accepts every undecided change, one after another. It stops at the first the API refuses, and shows the page as it is then. */
  acceptAll(resume: ResumeVersion): Promise<void> {
    return this.run(async () => {
      try {
        for (const change of resume.changes) {
          if (change.id && change.decision === 'PROPOSED') await this.api.decideResumeChange(resume.id, change.id, 'ACCEPTED');
        }
      } finally { await this.load(); }
    }, false, true);
  }

  requestApproval(resume: ResumeVersion): Promise<void> {
    return this.run(async () => {
      await this.api.requestResumeApproval(resume.id);
      this.notify.success(`Approval asked for ${decisionCounts(resume).accepted} accepted change(s). Review it under Approvals; nothing is written until it is executed.`);
    }, true, true);
  }
  previewResume(resume: ResumeVersion): Promise<void> {
    return this.run(async () => {
      this.notify.previewResume(await this.api.resumePreview(resume.id));
    }, false);
  }
  draftRecruiter(): Promise<void> {
    return this.run(async () => {
      const drafted = await this.api.recruiterEmail(this.jobId, this.recipient);
      const notes = drafted.notes ?? [];
      this.prepareNotes.set(notes);
      if (notes.length) this.notify.info('Recruiter email drafted, with sentences left out; the note above the tabs names them. Nothing has been sent.');
      else this.notify.success('Recruiter email drafted. Nothing has been sent.');
    });
  }
  saveContact(status: 'USER_PROVIDED' | 'NOT_FOUND'): Promise<void> {
    return this.run(async () => {
      await this.api.setRecruiterContact(this.jobId, status, null, status === 'NOT_FOUND' ? null : this.recipient, status === 'NOT_FOUND' ? null : this.contactSource);
      this.notify.success(status === 'NOT_FOUND' ? 'Marked as no recruiter contact found.' : 'Recruiter contact saved.');
    });
  }

  /**
   * Runs an action with the page marked busy, and reads the page again after it. An action taken deep in a tab also
   * shows its error as a toast (`toastError`), as the page's alert stands above the tabs and may be out of view.
   */
  private async run(action: () => Promise<void>, reload = true, toastError = false): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { await action(); if (reload) await this.load(); }
    catch (e) { const message = describeError(e); this.error.set(message); if (toastError) this.notify.error(message); }
    finally { this.busy.set(false); }
  }
}
