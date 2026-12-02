import type { StepTiming } from '../../services/rag_service';
import './step_timings.less';

interface StepTimingsProps {
  title: string;
  timings: readonly StepTiming[];
}

const SECONDS_DECIMALS = 2;

/** The seconds each step of making the Word Content took. Nothing is shown for a content that has no timings. */
const StepTimings = ({ title, timings }: StepTimingsProps) =>
  timings.length === 0 ? null : (
    <dl className="step-timings" aria-label={title}>
      <dt className="step-timings__title">{title}</dt>
      {timings.map(({ step, seconds }, position) => (
        <div className="step-timings__row" key={`${position}-${step}`}>
          <dd className="step-timings__step">{step}</dd>
          <dd className="step-timings__seconds">{seconds.toFixed(SECONDS_DECIMALS)} s</dd>
        </div>
      ))}
    </dl>
  );

export default StepTimings;
