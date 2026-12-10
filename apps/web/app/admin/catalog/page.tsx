import { Suspense } from 'react';
import { CatalogAdmin } from '@/components/admin/CatalogAdmin';

export default function AdminCatalogPage() {
  return <Suspense fallback={null}><CatalogAdmin /></Suspense>;
}
