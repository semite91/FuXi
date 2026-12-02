// Phase 11 section I: the picture and the name at the top of the menu.
import { fireEvent, render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import UserHeader from './user_header';

test('I1 the header shows the picture and the name', () => {
  render(<UserHeader name="Learner One" picture="https://lh3.example/a.png" />);

  expect(screen.getByRole('img', { name: 'Learner One' })).toHaveAttribute('src', 'https://lh3.example/a.png');
  expect(screen.getByText('Learner One')).toBeInTheDocument();
});

test('I2 the picture comes before the name in one vertical column', () => {
  const { container } = render(<UserHeader name="Learner One" picture="https://lh3.example/a.png" />);

  const [first, second] = Array.from(container.querySelector('.user-header')?.children ?? []);

  expect(first.tagName).toBe('IMG');
  expect(second).toHaveTextContent('Learner One');
});

test('I3 a missing or broken picture shows the first letter of the name', () => {
  const { rerender } = render(<UserHeader name="learner" picture={null} />);
  expect(screen.getByRole('img', { name: 'learner' })).toHaveTextContent('L');

  rerender(<UserHeader name="learner" picture="https://lh3.example/broken.png" />);
  fireEvent.error(screen.getByRole('img', { name: 'learner' }));

  expect(screen.getByRole('img', { name: 'learner' })).toHaveTextContent('L');
});

test('I5 the picture has the name as alternative text and does not send a referrer', () => {
  render(<UserHeader name="Learner One" picture="https://lh3.example/a.png" />);

  expect(screen.getByRole('img', { name: 'Learner One' })).toHaveAttribute('referrerpolicy', 'no-referrer');
});
