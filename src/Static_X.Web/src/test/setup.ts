import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach } from 'vitest';

afterEach(cleanup);

// jsdom does not implement media playback; the player only pauses and releases its source on close.
HTMLMediaElement.prototype.pause = () => {};
HTMLMediaElement.prototype.load = () => {};
