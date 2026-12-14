import { Injectable } from '@angular/core';

export interface RuntimeConfigValues {
  /** Base URL of the CaseTrack API, without a trailing slash. Empty = same origin. */
  apiBaseUrl: string;
  /** True on the public demo: the API is answered in the browser from bundled data. */
  demo: boolean;
}

const LOCAL_API = 'http://localhost:5212';

/**
 * Read from config.json at startup, so one build runs against any API (local or demo)
 * without rebuilding. Loaded before the app bootstraps; see main.ts.
 */
@Injectable({ providedIn: 'root' })
export class RuntimeConfig implements RuntimeConfigValues {
  apiBaseUrl = LOCAL_API;
  demo = false;

  static async load(): Promise<RuntimeConfigValues> {
    try {
      const response = await fetch('config.json', { cache: 'no-cache' });
      if (response.ok) {
        return (await response.json()) as RuntimeConfigValues;
      }
    } catch {
      // Fall through to defaults: local development against the API on port 5212.
    }
    return { apiBaseUrl: LOCAL_API, demo: false };
  }
}
