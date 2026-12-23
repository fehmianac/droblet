import { ImageSlot } from '@/components/ui/ImageSlot';

/** The round brand mark of Markalarım (40 pt): the logo when there is one, else its monogram. */
export function BrandAvatar({ name, logoUrl, large = false }: { name: string; logoUrl?: string | null; large?: boolean }) {
  return <ImageSlot uri={logoUrl ?? null} className={`${large ? 'h-[42px] w-[42px]' : 'h-10 w-10'} rounded-pill`} placeholder={{ kind: 'avatar', name }} />;
}
