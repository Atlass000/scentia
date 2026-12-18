export type CatalogItem = {
  id: string; name: string; brand: string; brandSlug: string; year: number | null; family: string | null; gender: string | null; reviewed: boolean;
};
export type CatalogPage = { items: CatalogItem[]; page: number; pageSize: number; total: number };
export type BrandItem = { slug: string; name: string; fragrances: number };
