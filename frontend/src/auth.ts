import { API_BASE } from "./api";

/** The signed-in Maintenance user (TEC-01), as returned by POST /api/auth/login. */
export type SessionUser = {
  id: string;
  displayName: string;
  role: string;
  technicianId?: number | null;
  permissions: string[];
};

export type Session = { token: string; expiresAt: string; user: SessionUser };

const KEY = "maintenance.session";
let current: Session | null = load();
const listeners = new Set<(s: Session | null) => void>();

function load(): Session | null {
  try {
    const raw = sessionStorage.getItem(KEY);
    if (!raw) return null;
    const s = JSON.parse(raw) as Session;
    return new Date(s.expiresAt).getTime() > Date.now() ? s : null;
  } catch {
    return null;
  }
}

function save(s: Session | null) {
  current = s;
  try {
    if (s) sessionStorage.setItem(KEY, JSON.stringify(s));
    else sessionStorage.removeItem(KEY);
  } catch {
    // storage unavailable: the session lasts until the page is reloaded
  }
  listeners.forEach((l) => l(s));
}

export const getSession = () => current;

/** Subscribes to sign-in / sign-out. Returns the unsubscribe function. */
export function onSessionChange(listener: (s: Session | null) => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** True when the signed-in user's role grants the permission (names match MaintenancePermission). */
export const can = (permission: string) => !!current?.user.permissions.includes(permission);

/** Friendly role name, e.g. "Maintenance.Manager" -> "Manager". */
export const roleLabel = (role: string) => role.replace(/^Maintenance\./, "");

/** Signs in. Returns an error message, or null on success. */
export async function signIn(username: string, password: string): Promise<string | null> {
  try {
    const response = await fetch(`${API_BASE}/auth/login`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ username, password }),
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) return data.message ?? `Sign-in failed (HTTP ${response.status}).`;
    save(data as Session);
    return null;
  } catch {
    return "Cannot reach the Maintenance API.";
  }
}

export const signOut = () => save(null);

/**
 * Adds "Authorization: Bearer <token>" to every request sent to the Maintenance API,
 * and signs the user out if the API answers 401 (expired or invalid token).
 */
export function installAuthFetch() {
  const original = window.fetch.bind(window);
  window.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
    if (!url.startsWith(API_BASE) || !current) return original(input, init);

    const headers = new Headers(init?.headers ?? (input instanceof Request ? input.headers : undefined));
    headers.set("Authorization", `Bearer ${current.token}`);
    const response = await original(input, { ...init, headers });
    if (response.status === 401 && !url.endsWith("/auth/login")) save(null);
    return response;
  };
}
