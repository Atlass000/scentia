/** Message key for a confidence label from the API; anything unknown is treated as "not enough data". */
export function confidenceKey(value: string | undefined | null) {
  switch (value) {
    case 'early': return 'rankings.confidence.early';
    case 'fair': return 'rankings.confidence.fair';
    case 'solid': return 'rankings.confidence.solid';
    default: return 'rankings.confidence.none';
  }
}
