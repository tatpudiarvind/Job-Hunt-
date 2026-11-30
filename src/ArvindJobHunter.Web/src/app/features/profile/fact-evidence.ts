/** "Skills · paragraph 5": where in the document the text stands. Positions are stored from zero and shown from one. */
export function evidenceLocation(documentName: string, section: string | null, paragraph: number | null): string {
  const unit = documentName.toLowerCase().endsWith('.pdf') ? 'line' : 'paragraph';
  return [section, paragraph === null ? null : `${unit} ${paragraph + 1}`].filter(part => !!part).join(' · ');
}

export const PROFILE_FIELD_LABELS: Record<string, string> = { NAME: 'Name', CURRENT_ROLE: 'Current role', CURRENT_COMPANY: 'Current company' };

/** Who read the document: the built-in rules or a named model. */
export function readBy(method: string, llmProvider: string | null, llmModel: string | null): string {
  if (method !== 'LLM') return 'built-in rules on this computer';
  const provider = llmProvider || 'an AI provider';
  return llmModel ? `${provider} (${llmModel})` : provider;
}
