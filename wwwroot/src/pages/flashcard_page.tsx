import { useSearchParams } from 'react-router';
import FlashcardBack from '../components/flashcard_back/flashcard_back';
import FlashcardCarousel from '../components/flashcard_carousel/flashcard_carousel';
import FlashcardFront from '../components/flashcard_front/flashcard_front';
import PageCard from '../components/page_card/page_card';
import Skeleton from '../components/skeleton/skeleton';
import StatusMessage from '../components/status_message/status_message';
import StepTimings from '../components/step_timings/step_timings';
import WordContentMusic from '../components/word_content_music/word_content_music';
import WordContentPicture from '../components/word_content_picture/word_content_picture';
import WordContentText from '../components/word_content_text/word_content_text';
import { WORD_IDS_QUERY } from '../constants/routes';
import { APP_TEXTS, FLASHCARD_TEXTS, HISTORY_TEXTS } from '../constants/texts';
import { useFlashcardDeck, type Flashcard } from '../hooks/use_flashcard_deck';
import { parseWordContent } from '../utils/word_content';
import { renderWordHistory } from './word_history_content';

const FRONT_SIDE = 'front';
const BACK_SIDE = 'back';

const renderUnavailable = () => <StatusMessage text={FLASHCARD_TEXTS.contentUnavailable} />;

/** The layout of a ready Word Content. A picture that fails to load calls onPictureError. */
const renderReadyContent = (card: Flashcard, onPictureError: () => void) => {
  const parsed = parseWordContent(card.content ?? '');

  switch (parsed.kind) {
    case 'text':
      return (
        <WordContentText title={parsed.title} content={parsed.content} sourceReference={parsed.sourceReference} />
      );
    case 'photo':
      return <WordContentPicture imageUrl={parsed.imageUrl} alt={card.word.name} onError={onPictureError} />;
    case 'music':
      return (
        <WordContentMusic
          songTitle={parsed.songTitle}
          artist={parsed.artist}
          lyricsExcerpt={parsed.lyricsExcerpt}
          songUrl={parsed.songUrl}
        />
      );
    default:
      return renderUnavailable();
  }
};

const renderContent = (card: Flashcard, onPictureError: () => void) => {
  if (card.contentStatus === 'loading') {
    return (
      <>
        <StatusMessage kind="hidden" text={FLASHCARD_TEXTS.loadingContent} />
        <Skeleton size="block" />
      </>
    );
  }

  return card.contentStatus === 'ready' ? renderReadyContent(card, onPictureError) : renderUnavailable();
};

interface FlashcardDeckProps {
  /** Null loads the Due Words. */
  wordIds: string | null;
}

const FlashcardDeck = ({ wordIds }: FlashcardDeckProps) => {
  const deck = useFlashcardDeck(wordIds);
  const { card } = deck;

  if (deck.status === 'loading') {
    return (
      <PageCard layout="centered">
        <StatusMessage text={APP_TEXTS.loading} />
      </PageCard>
    );
  }

  if (deck.status === 'error') {
    return (
      <PageCard layout="centered">
        <StatusMessage kind="error" text={deck.loadError} />
      </PageCard>
    );
  }

  if (deck.status === 'empty' || deck.status === 'done' || card === undefined) {
    return (
      <PageCard layout="centered">
        <StatusMessage
          kind="message"
          text={deck.status === 'done' ? FLASHCARD_TEXTS.done : FLASHCARD_TEXTS.noWords}
        />
      </PageCard>
    );
  }

  const notice = deck.actionError === '' ? undefined : <StatusMessage kind="error" text={deck.actionError} />;
  const side = card.isAnswered ? BACK_SIDE : FRONT_SIDE;

  return (
    <FlashcardCarousel slideKey={`${card.word.id}-${side}`}>
      <PageCard>
        {card.isAnswered ? (
          <FlashcardBack
            translation={card.word.translation}
            name={card.word.name}
            content={
              <>
                {renderContent(card, () => deck.markContentUnavailable(card.word.id))}
                <StepTimings title={FLASHCARD_TEXTS.stepTimings} timings={card.timings} />
              </>
            }
            reinforcementLabel={FLASHCARD_TEXTS.reinforcement}
            previousLabel={FLASHCARD_TEXTS.previous}
            nextLabel={FLASHCARD_TEXTS.next}
            historyLabel={HISTORY_TEXTS.title}
            onReinforce={deck.reinforce}
            onPrevious={deck.index > 0 ? deck.goPrevious : undefined}
            onNext={deck.isLast ? deck.finish : deck.goNext}
            isHistoryOpen={deck.isHistoryOpen}
            onToggleHistory={deck.toggleHistory}
            history={renderWordHistory(deck.history)}
            notice={notice}
          />
        ) : (
          <FlashcardFront
            question={FLASHCARD_TEXTS.question}
            word={card.word.name}
            yesLabel={APP_TEXTS.yes}
            noLabel={APP_TEXTS.no}
            onAnswer={deck.answer}
            notice={notice}
          />
        )}
      </PageCard>
    </FlashcardCarousel>
  );
};

interface FlashcardPageProps {
  /** True for the notification route, which reads the Word ids from the address. */
  usesWordIds: boolean;
}

const DUE_WORDS_KEY = 'due';

/**
 * The Flashcard carousel. It is filled by a notification's Word ids or by the Due Words.
 * New Word ids start a new deck, so the position of the old one is not kept.
 */
const FlashcardPage = ({ usesWordIds }: FlashcardPageProps) => {
  const [searchParams] = useSearchParams();
  const queryValue = usesWordIds ? searchParams.get(WORD_IDS_QUERY) : null;
  const wordIds = queryValue === '' ? null : queryValue;

  return <FlashcardDeck key={wordIds ?? DUE_WORDS_KEY} wordIds={wordIds} />;
};

export default FlashcardPage;
