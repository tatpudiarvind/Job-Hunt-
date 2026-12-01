/** A status in words: AWAITING_APPROVAL is “Awaiting approval”, HR_INTERVIEW is “HR interview”. */
export function statusLabel(status: string): string {
  const text = status.split('_').map(word => word === 'HR' ? word : word.toLowerCase()).join(' ');
  return text.charAt(0).toUpperCase() + text.slice(1);
}
