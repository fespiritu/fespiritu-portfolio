import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { RuntimeConfig } from './app/core/runtime-config';

// Load config.json first, so the API address (or demo mode) is known before any request.
RuntimeConfig.load().then((values) => {
  const config = { ...appConfig, providers: [...appConfig.providers, { provide: RuntimeConfig, useValue: values }] };
  return bootstrapApplication(App, config);
}).catch((err) => console.error(err));
