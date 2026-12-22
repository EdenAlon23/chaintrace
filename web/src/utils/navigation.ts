/** Only same-site paths: "?next=https://evil.example" must not turn sign-in into an open redirect. */
export function safeNext(next: string | null): string {
  return next && next.startsWith('/') && !next.startsWith('//') && !next.startsWith('/\\') ? next : '/lookup'
}
