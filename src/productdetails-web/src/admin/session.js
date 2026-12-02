const SESSION_KEY = "productdetails-admin-session";

export function loadSession() {
  try {
    const session = JSON.parse(sessionStorage.getItem(SESSION_KEY));
    if (typeof session?.token === "string" && session.token && !isExpired(session)) {
      return session;
    }
  } catch {
    return null;
  }
  return null;
}

export function saveSession(session) {
  sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
}

export function clearSession() {
  sessionStorage.removeItem(SESSION_KEY);
}

export function isExpired(session) {
  return !(Date.parse(session.expiresAtUtc) > Date.now());
}
