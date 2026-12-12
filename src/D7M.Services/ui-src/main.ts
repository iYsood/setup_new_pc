/* D7M Services · UI entry. build.mjs bundles this into ui/app.js. */
import * as i18n from './i18n';
import './i18n-extra';
import * as app from './app';
import * as features from './features';
import * as systems from './systems';
import * as security from './security';

// The page's HTML calls these from onclick="..." attributes, so they stay reachable by name.
Object.assign(window, i18n, app, features, systems, security);

// Outside the app (design previews, UI tests) the mock backend stands in for the host.
if (app.hasHost) app.start();
else {
  const s = document.createElement('script');
  s.src = 'mock.js'; s.onload = s.onerror = () => app.start();
  document.head.appendChild(s);
}
