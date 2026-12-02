import { useEffect, useState } from 'react';
import './rotating_word.less';

const SHOW_MILLISECONDS = 1500;
const FADE_MILLISECONDS = 250;
const REDUCED_MOTION_QUERY = '(prefers-reduced-motion: reduce)';

interface RotatingWordProps {
  words: readonly string[];
}

/** One word that fades out and is replaced by the next one, again and again. With reduced motion it stays on the first word. */
const RotatingWord = ({ words }: RotatingWordProps) => {
  const [index, setIndex] = useState(0);
  const [isFading, setIsFading] = useState(false);

  useEffect(() => {
    if (words.length < 2 || window.matchMedia?.(REDUCED_MOTION_QUERY).matches === true) {
      return undefined;
    }

    let fadeTimer: ReturnType<typeof setTimeout> | undefined;
    const rotateTimer = setInterval(() => {
      setIsFading(true);
      fadeTimer = setTimeout(() => {
        setIndex((current) => (current + 1) % words.length);
        setIsFading(false);
      }, FADE_MILLISECONDS);
    }, SHOW_MILLISECONDS);

    return () => {
      clearInterval(rotateTimer);
      clearTimeout(fadeTimer);
    };
  }, [words]);

  return (
    <span className={isFading ? 'rotating-word rotating-word--fading' : 'rotating-word'} aria-hidden="true">
      {words[index]}
    </span>
  );
};

export default RotatingWord;
