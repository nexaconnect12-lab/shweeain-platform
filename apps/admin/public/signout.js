// Sign-out, second step (src/app/auth/logout/route.ts): sends the form to the identity provider's end-session endpoint
// as soon as the page has loaded. Loaded with the page's CSP nonce; without JavaScript the person presses the button.
document.getElementById('end-session')?.submit();
