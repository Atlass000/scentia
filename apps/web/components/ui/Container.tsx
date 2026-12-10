import type { ReactNode } from 'react';

export function Container({ children, narrow = false }: { children: ReactNode; narrow?: boolean }) {
  return <div className={`mx-auto w-full px-6 py-10 ${narrow ? 'max-w-md' : 'max-w-4xl'}`}>{children}</div>;
}
