// admin/src/pages/_app.tsx — every page is behind the admin gate.
import type { AppProps } from 'next/app';
import AdminGate from '../components/AdminGate';

export default function AdminApp({ Component, pageProps }: AppProps) {
  return (
    <AdminGate>
      <Component {...pageProps} />
    </AdminGate>
  );
}
