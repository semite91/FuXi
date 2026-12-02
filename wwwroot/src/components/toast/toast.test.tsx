import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, test } from 'vitest';
import { dismissToast, showToast } from '../../services/toast_store';
import ToastRegion from './toast';

const RECT = { left: 100, right: 300, top: 500, bottom: 560, width: 200, height: 60, x: 100, y: 500, toJSON: () => ({}) };
let toastId = 0;

beforeEach(() => {
  Object.defineProperty(window, 'innerWidth', { value: 1000, configurable: true });
  Object.defineProperty(window, 'innerHeight', { value: 800, configurable: true });
  HTMLElement.prototype.setPointerCapture = () => undefined;
  HTMLElement.prototype.getBoundingClientRect = () => RECT as DOMRect;
  render(<ToastRegion closeLabel="Close" />);
  act(() => {
    toastId = showToast('progress', 'Updating');
  });
});

afterEach(() => act(() => dismissToast(toastId)));

test('a toast moves with the pointer and stays where it is dropped', () => {
  const toast = screen.getByRole('status');

  fireEvent.pointerDown(toast, { button: 0, clientX: 150, clientY: 520, pointerId: 1 });
  fireEvent.pointerMove(toast, { clientX: 250, clientY: 420, pointerId: 1 });
  fireEvent.pointerUp(toast, { pointerId: 1 });
  fireEvent.pointerMove(toast, { clientX: 900, clientY: 100, pointerId: 1 });

  expect(toast.style.transform).toBe('translate(100px, -100px)');
});

test('a toast cannot be dragged out of the window', () => {
  const toast = screen.getByRole('status');

  fireEvent.pointerDown(toast, { button: 0, clientX: 150, clientY: 520, pointerId: 1 });
  fireEvent.pointerMove(toast, { clientX: 5000, clientY: -5000, pointerId: 1 });

  expect(toast.style.transform).toBe('translate(700px, -500px)');
});

test('a drag that starts on the close button does not move the toast', () => {
  act(() => {
    toastId = showToast('error', 'Failed');
  });
  const toast = screen.getByRole('alert');

  fireEvent.pointerDown(screen.getByRole('button', { name: 'Close' }), { button: 0, clientX: 150, clientY: 520, pointerId: 1 });
  fireEvent.pointerMove(toast, { clientX: 250, clientY: 420, pointerId: 1 });

  expect(toast.style.transform).toMatch(/^translate\(0px/);
});
