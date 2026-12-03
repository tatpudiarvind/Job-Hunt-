import { HELP_ARTICLES, HELP_CATEGORIES } from './help-content';
import { queryHelpArticles } from './help.utils';

describe('Help content', () => {
  it('gives every article an id of its own, a category the Help Center lists, and an answer', () => {
    const ids = HELP_ARTICLES.map(a => a.id);
    const categories = new Set(HELP_CATEGORIES.map(c => c.key));

    expect(new Set(ids).size).toBe(ids.length);
    for (const article of HELP_ARTICLES) {
      expect(categories.has(article.category), article.id).toBe(true);
      expect(article.answer.trim().length, article.id).toBeGreaterThan(0);
    }
  });

  it('answers what an AI provider receives, including the analysis that runs before a letter or an email', () => {
    const [first] = queryHelpArticles(HELP_ARTICLES, 'What is sent to the AI provider?');

    expect(first.id).toBe('ai-provider-data');
    expect(first.answer).toContain('The Demo provider works on this computer and sends nothing.');
    expect(first.answer).toContain('Analysing a job sends its title, company and description; the fit score is then worked out on this computer by fixed rules, and your verified skills are not sent for it.');
    expect(first.answer).toContain(
      'A job that has not been analysed yet is analysed first when you prepare an application or draft an email, which sends its description as well. A match that is out of date because your verified skills changed is worked out again on this computer from the analysis that is stored, and nothing is sent for that.');
    expect(first.answer).toContain('This applies in Demo and Dry Run modes as well');
  });

  it('says how a fit score is worked out, that no model gives it, and what a part that is left out means', () => {
    const [first] = queryHelpArticles(HELP_ARTICLES, 'How is the fit score worked out?');

    expect(first.id).toBe('fit-score');
    // The weights of JobFitScoring, in its order.
    expect(first.answer).toContain('required skills (45 points), preferred skills (10), role (15), location (10), work mode (5), visa sponsorship (10) and freshness (5)');
    expect(first.answer).toContain('A skill of the posting counts only when one of your verified skills covers it.');
    expect(first.answer).toContain('missing information neither raises nor lowers it');
    expect(first.answer).toContain('only when the score rests on required skills');
    // Review 3: the same job does not always get the same score, because analysing it again may read it differently.
    expect(first.answer).toContain('the same analysis, the same skills and the same preferences always give the same score');
    expect(first.answer).not.toContain('given by an AI model');
    expect(first.answer).toContain('choose “Update score” on the job page');
  });

  it('says what executing an approved action does in each mode, and that the mode does not choose the provider', () => {
    const modes = HELP_ARTICLES.find(a => a.id === 'runtime-modes')!;

    expect(modes.answer).toContain('In Demo and Dry Run modes the result is only recorded on this computer');
    expect(modes.answer).toContain('Live mode writes the document, uses Gmail or submits the application form in the browser');
    expect(modes.answer).toContain('The mode does not choose who analyses jobs and writes the proposals.');
  });

  it('finds the setup check, Insights and AI usage when asked in the words of their pages', () => {
    expect(queryHelpArticles(HELP_ARTICLES, 'diagnostics file')[0].id).toBe('setup-check');
    expect(queryHelpArticles(HELP_ARTICLES, 'Something does not work')[0].id).toBe('setup-check');
    expect(queryHelpArticles(HELP_ARTICLES, 'What do the Insights figures count?')[0].id).toBe('insights');
    expect(queryHelpArticles(HELP_ARTICLES, 'response rate')[0].id).toBe('insights');
    expect(queryHelpArticles(HELP_ARTICLES, 'AI usage cost')[0].id).toBe('ai-usage');
    expect(queryHelpArticles(HELP_ARTICLES, 'tokens')[0].id).toBe('ai-usage');
  });
});
