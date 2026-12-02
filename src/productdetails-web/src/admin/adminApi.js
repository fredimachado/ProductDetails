import { API_URL, PROMOTION_API_URL } from "../config";
import { loadSession } from "./session";

const loginErrors = {
  401: "Wrong password",
  429: "Too many attempts, wait a minute",
  503: "Admin login is disabled on this server",
};

export class AdminApiError extends Error {
  constructor(status, messages) {
    super(messages.join("\n"));
    this.status = status;
    this.messages = messages;
  }
}

function notifyUnauthorized(expired = false) {
  window.dispatchEvent(new CustomEvent("productdetails-admin-unauthorized", { detail: { expired } }));
}

async function postJson(url, body, token) {
  const headers = { "Content-Type": "application/json" };
  if (token !== undefined) {
    // Read storage again so expiry is checked at the time of the request.
    const session = loadSession();
    if (session?.token !== token) {
      notifyUnauthorized(!session);
      throw new AdminApiError(0, ["Your admin session is no longer valid"]);
    }
    headers.Authorization = `Bearer ${token}`;
  }

  const response = await fetch(url, {
    method: "POST",
    headers,
    body: JSON.stringify(body),
  });
  if (response.ok) return response;

  if (token !== undefined && (response.status === 401 || response.status === 403)) {
    notifyUnauthorized();
  }

  const error = await response.json().catch(() => null);
  const messages = Object.values(error?.errors ?? {}).flat();
  throw new AdminApiError(
    response.status,
    messages.length ? messages : [error?.reason ?? `HTTP ${response.status}`],
  );
}

export async function login(password) {
  try {
    const response = await postJson(`${API_URL}/auth/login`, { password });
    return response.json();
  } catch (error) {
    if (error instanceof AdminApiError && loginErrors[error.status]) {
      throw new AdminApiError(error.status, [loginErrors[error.status]]);
    }
    throw error;
  }
}

export async function insertProduct(token, product) {
  return postJson(`${API_URL}/products/insert`, product, token);
}

export async function updateProduct(token, product) {
  return postJson(`${API_URL}/products/update`, product, token);
}

export async function assignProductTag(token, stockcode, category) {
  return postJson(`${API_URL}/products/tags/assign`, { stockcode, category }, token);
}

export async function removeProductTag(token, stockcode, category) {
  return postJson(`${API_URL}/products/tags/remove`, { stockcode, category }, token);
}

export async function createPromotion(token, promo) {
  return postJson(`${PROMOTION_API_URL}/promotions`, promo, token);
}

export async function stopPromotion(token, stockcode) {
  return postJson(`${PROMOTION_API_URL}/promotions/stop`, { stockcode }, token);
}
