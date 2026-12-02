import { useRef, useState, type PointerEvent } from 'react';
import { dismissToast, useToasts, type Toast, type ToastKind } from '../../services/toast_store';
import './toast.less';

interface ToastRegionProps {
  closeLabel: string;
}

const KIND_ROLES: Record<ToastKind, 'status' | 'alert'> = {
  progress: 'status',
  success: 'status',
  error: 'alert',
};

interface Offset {
  x: number;
  y: number;
}

interface DragStart {
  pointerX: number;
  pointerY: number;
  offset: Offset;
  rect: DOMRect;
}

const clamp = (value: number, min: number, max: number) => Math.min(Math.max(value, min), max);

/** One toast that the Learner can drag anywhere on the screen. It stays inside the window and where it was dropped. */
const DraggableToast = ({ toast, closeLabel }: { toast: Toast; closeLabel: string }) => {
  const [offset, setOffset] = useState<Offset>({ x: 0, y: 0 });
  const [isDragging, setIsDragging] = useState(false);
  const drag = useRef<DragStart | null>(null);

  const start = (event: PointerEvent<HTMLDivElement>) => {
    // The close button keeps its click.
    if (event.button !== 0 || (event.target as HTMLElement).closest('button')) {
      return;
    }
    event.currentTarget.setPointerCapture(event.pointerId);
    drag.current = {
      pointerX: event.clientX,
      pointerY: event.clientY,
      offset,
      rect: event.currentTarget.getBoundingClientRect(),
    };
    setIsDragging(true);
  };
  const move = (event: PointerEvent<HTMLDivElement>) => {
    const from = drag.current;
    if (!from) {
      return;
    }
    const deltaX = clamp(event.clientX - from.pointerX, -from.rect.left, window.innerWidth - from.rect.right);
    const deltaY = clamp(event.clientY - from.pointerY, -from.rect.top, window.innerHeight - from.rect.bottom);
    setOffset({ x: from.offset.x + deltaX, y: from.offset.y + deltaY });
  };
  const end = () => {
    drag.current = null;
    setIsDragging(false);
  };

  return (
    <div
      className={`toast toast--${toast.kind}${isDragging ? ' toast--dragging' : ''}`}
      role={KIND_ROLES[toast.kind]}
      style={{ transform: `translate(${offset.x}px, ${offset.y}px)` }}
      onPointerDown={start}
      onPointerMove={move}
      onPointerUp={end}
      onPointerCancel={end}
    >
      {toast.kind === 'progress' && <span className="toast__spinner" aria-hidden="true" />}
      <span className="toast__text">{toast.text}</span>
      {toast.kind !== 'progress' && (
        <button type="button" className="toast__close" aria-label={closeLabel} onClick={() => dismissToast(toast.id)}>
          &times;
        </button>
      )}
    </div>
  );
};

/** The toasts at the bottom of every page, so the Learner keeps using the app. A progress toast has no close button: it changes when its work ends. */
const ToastRegion = ({ closeLabel }: ToastRegionProps) => {
  const toasts = useToasts();

  if (toasts.length === 0) {
    return null;
  }

  return (
    <div className="toast-region">
      {toasts.map((toast) => (
        <DraggableToast key={toast.id} toast={toast} closeLabel={closeLabel} />
      ))}
    </div>
  );
};

export default ToastRegion;
