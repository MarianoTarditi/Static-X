import { useCallback, useEffect, useState } from 'react';

/**
 * Reception tablet link: the device ID and credential returned once by POST /api/reception/devices, kept on this
 * browser so reception mode can send the device heartbeat. The credential only advances the device's last contact
 * (Reception.md); it cannot sign in, redeem passes or authorize staff actions, so it lives in localStorage.
 */
export interface DeviceLink { id: string; token: string }
export type HeartbeatState = 'unlinked' | 'checking' | 'connected' | 'rejected' | 'offline';

export const DEVICE_LINK_KEY = 'static-x.reception-device';
export const HEARTBEAT_INTERVAL_MS = 30_000;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const TOKEN = /^[0-9a-f]{64}$/i;

/** Normalizes pasted values; returns null when either does not match the registration response format. */
export function parseDeviceLink(id: string, token: string): DeviceLink | null {
  const cleanId = id.trim().toLowerCase();
  const cleanToken = token.replace(/\s+/g, '');
  return GUID.test(cleanId) && TOKEN.test(cleanToken) ? { id: cleanId, token: cleanToken } : null;
}

export function readDeviceLink(): DeviceLink | null {
  try {
    const raw = window.localStorage.getItem(DEVICE_LINK_KEY);
    if (!raw) return null;
    const value: unknown = JSON.parse(raw);
    if (!value || typeof value !== 'object' || !('id' in value) || !('token' in value) ||
      typeof value.id !== 'string' || typeof value.token !== 'string') return null;
    return parseDeviceLink(value.id, value.token);
  } catch {
    return null;
  }
}

export function saveDeviceLink(link: DeviceLink | null) {
  try {
    if (link) window.localStorage.setItem(DEVICE_LINK_KEY, JSON.stringify(link));
    else window.localStorage.removeItem(DEVICE_LINK_KEY);
  } catch {
    // Storage may be unavailable (private mode); the link then lasts only for this page.
  }
}

/**
 * Bodyless heartbeat with the device bearer credential and no cookie or CSRF token.
 * 204 → connected; 401 → rejected (invalid, revoked or disabled gym); anything else → offline.
 */
export async function sendHeartbeat(link: DeviceLink, signal?: AbortSignal): Promise<Exclude<HeartbeatState, 'unlinked' | 'checking'>> {
  try {
    const response = await fetch(`/api/reception/devices/${encodeURIComponent(link.id)}/heartbeat`, {
      method: 'POST', credentials: 'omit', cache: 'no-store', redirect: 'error', referrerPolicy: 'no-referrer', signal,
      headers: { Authorization: `Bearer ${link.token}` },
    });
    if (response.status === 204) return 'connected';
    return response.status === 401 ? 'rejected' : 'offline';
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    return 'offline';
  }
}

/** Holds this browser's tablet link and sends a heartbeat now and every 30 s; a rejected credential stops the loop. */
export function useDeviceHeartbeat() {
  const [link, setLink] = useState<DeviceLink | null>(readDeviceLink);
  const [state, setState] = useState<HeartbeatState>(() => (link ? 'checking' : 'unlinked'));

  useEffect(() => {
    if (!link) return;
    const controller = new AbortController();
    let timer: number | undefined;
    const beat = async () => {
      try {
        const next = await sendHeartbeat(link, controller.signal);
        setState(next);
        if (next !== 'rejected') timer = window.setTimeout(() => void beat(), HEARTBEAT_INTERVAL_MS);
      } catch {
        // Aborted on unmount or link change.
      }
    };
    void beat();
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [link]);

  const changeLink = useCallback((next: DeviceLink | null) => {
    saveDeviceLink(next);
    setState(next ? 'checking' : 'unlinked');
    setLink(next);
  }, []);

  return { link, state, setLink: changeLink };
}
