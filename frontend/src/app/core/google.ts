/** Minimal typings for the parts of Google Identity Services we use. */
interface GoogleAccountsId {
  initialize(options: { client_id: string; callback: (response: { credential: string }) => void; ux_mode?: 'popup' }): void;
  renderButton(
    parent: HTMLElement,
    options: { theme?: string; size?: string; text?: string; shape?: string; width?: number; locale?: string },
  ): void;
}

declare global {
  interface Window {
    google?: { accounts: { id: GoogleAccountsId } };
  }
}

let scriptLoading: Promise<void> | undefined;

function loadScript(locale: 'ar' | 'en'): Promise<void> {
  scriptLoading ??= new Promise<void>((resolve, reject) => {
    const script = document.createElement('script');
    script.src = `https://accounts.google.com/gsi/client?hl=${locale}`;
    script.async = true;
    script.onload = () => resolve();
    script.onerror = () => {
      scriptLoading = undefined;
      reject(new Error('Google sign-in could not load'));
    };
    document.head.appendChild(script);
  });
  return scriptLoading;
}

/**
 * Draws the official "Sign in with Google" button into `parent`. Google hands us an ID token,
 * which the API checks before signing the user in.
 */
export async function renderGoogleButton(
  parent: HTMLElement,
  clientId: string,
  locale: 'ar' | 'en',
  onToken: (idToken: string) => void,
): Promise<void> {
  await loadScript(locale);
  const id = window.google?.accounts.id;
  if (!id) throw new Error('Google sign-in unavailable');
  id.initialize({ client_id: clientId, callback: r => onToken(r.credential), ux_mode: 'popup' });
  id.renderButton(parent, {
    theme: 'outline',
    size: 'large',
    text: 'continue_with',
    shape: 'pill',
    width: Math.min(parent.clientWidth || 320, 400),
    locale,
  });
}
