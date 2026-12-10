import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import './styles/design-system/tokens.css';
import './styles/design-system/bundle.css';
import './styles/global.css';
import { App } from './app/App';
import { initTheme } from './lib/theme';

initTheme();
createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>);
