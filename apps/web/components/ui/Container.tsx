import type { ReactNode } from 'react';

export function Container({ children, narrow = false }: { children: ReactNode; narrow?: boolean }) {
  return <div className={`mx-auto w-full px-5 py-12 md:px-[5%] ${narrow ? 'max-w-md' : 'max-w-5xl'}`}>{children}</div>;
}
