/**
 * The signed-in User's access token, read when a request is sent: never a dependency of a data hook. oidc-client-ts renews the
 * token silently every few minutes; when hooks depended on it, every renewal refetched every mounted GET of every open tab
 * (efficiency audit §5.1). App sets it on each render, before any child renders or runs an effect.
 */
let current: string | undefined;

export function accessToken(): string | undefined {
  return current;
}

/** Called by the app root on every render with the token `useAuth()` holds now. */
export function syncAccessToken(token: string | undefined) {
  current = token;
}
