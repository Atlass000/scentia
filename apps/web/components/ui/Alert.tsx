import type { ReactNode } from 'react';

const styles = {
  error: 'border-danger-line bg-danger-bg text-danger',
  success: 'border-success-line bg-success-bg text-success',
  info: 'border-line bg-surface-raised text-ink',
} as const;

// Errors are announced immediately (role=alert); success messages politely (role=status).
export function Alert({ kind, children }: { kind: keyof typeof styles; children: ReactNode }) {
  return (
    <div role={kind === 'error' ? 'alert' : 'status'} className={`rounded-control border p-3 text-sm ${styles[kind]}`}>
      {children}
    </div>
  );
}
