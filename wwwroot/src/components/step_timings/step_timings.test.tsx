import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import StepTimings from './step_timings';

describe('StepTimings', () => {
  it('lists each step with its seconds', () => {
    render(
      <StepTimings
        title="Step times"
        timings={[
          { step: 'gemini: retrieval.txt', seconds: 1.234 },
          { step: 'total', seconds: 4 },
        ]}
      />,
    );

    expect(screen.getByText('gemini: retrieval.txt')).toBeInTheDocument();
    expect(screen.getByText('1.23 s')).toBeInTheDocument();
    expect(screen.getByText('4.00 s')).toBeInTheDocument();
  });

  it('shows nothing without timings', () => {
    const { container } = render(<StepTimings title="Step times" timings={[]} />);

    expect(container).toBeEmptyDOMElement();
  });
});
