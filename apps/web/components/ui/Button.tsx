import Link from 'next/link';
import type { ButtonHTMLAttributes, ComponentProps } from 'react';

type Variant = 'primary' | 'secondary';

const base =
  'label-caps inline-flex min-h-11 items-center justify-center rounded-control px-5 py-2 transition-colors duration-200 disabled:opacity-50';
const variants: Record<Variant, string> = {
  primary: 'bg-brand text-brand-fg hover:bg-accent',
  secondary: 'border border-line-strong bg-transparent text-ink hover:border-ink hover:text-accent',
};

export function Button({ variant = 'primary', className = '', ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant }) {
  return <button className={`${base} ${variants[variant]} ${className}`} {...props} />;
}

export function ButtonLink({ variant = 'primary', className = '', ...props }: ComponentProps<typeof Link> & { variant?: Variant }) {
  return <Link className={`${base} ${variants[variant]} ${className}`} {...props} />;
}
