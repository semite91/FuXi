// Phase 11 login page: the welcome word that changes by itself.
import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import RotatingWord from './rotating_word';

const WORDS = ['Welcome', 'Hoş geldin', '欢迎'];
const ONE_ROUND = 1500 + 250;

const mockReducedMotion = (matches: boolean) =>
  vi.stubGlobal('matchMedia', vi.fn(() => ({ matches, addEventListener: vi.fn(), removeEventListener: vi.fn() })));

beforeEach(() => {
  vi.useFakeTimers();
  mockReducedMotion(false);
});

afterEach(() => {
  vi.useRealTimers();
});

test('the first word shows at once', () => {
  render(<RotatingWord words={WORDS} />);

  expect(screen.getByText('Welcome')).toBeInTheDocument();
});

test('each round replaces the word with the next one and starts again after the last', () => {
  render(<RotatingWord words={WORDS} />);

  act(() => void vi.advanceTimersByTime(ONE_ROUND));
  expect(screen.getByText('Hoş geldin')).toBeInTheDocument();

  act(() => void vi.advanceTimersByTime(ONE_ROUND * 2));
  expect(screen.getByText('Welcome')).toBeInTheDocument();
});

test('the word fades out before it is replaced', () => {
  render(<RotatingWord words={WORDS} />);

  act(() => void vi.advanceTimersByTime(1500));

  expect(screen.getByText('Welcome')).toHaveClass('rotating-word--fading');
});

test('with reduced motion the word never changes', () => {
  mockReducedMotion(true);
  render(<RotatingWord words={WORDS} />);

  act(() => void vi.advanceTimersByTime(ONE_ROUND * 3));

  expect(screen.getByText('Welcome')).toBeInTheDocument();
});

test('the timers stop when the word leaves the page', () => {
  const { unmount } = render(<RotatingWord words={WORDS} />);

  unmount();

  expect(vi.getTimerCount()).toBe(0);
});
