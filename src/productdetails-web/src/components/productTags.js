// How API tags map onto the product card (see "04 Product tags" in the Paper design system).
// The server owns the copy (tag.text); the client only picks the slot and color from tag.category.
// Categories not listed here render nothing.

// Flag slot: top-right of the image, one per card, highest priority first.
export const FLAG_COLORS = {
  FlashDeal: 'bg-tag-flash',
  Clearance: 'bg-tag-clearance',
  BestSeller: 'bg-tag-bestseller',
  New: 'bg-tag-new',
};

// Offer slot: under the price, at most two.
const OFFER_CATEGORIES = ['Save'];
const MAX_OFFERS = 2;

export function getFlagTag(tags) {
  const priority = Object.keys(FLAG_COLORS);
  return tags
    .filter(t => priority.includes(t.category))
    .sort((a, b) => priority.indexOf(a.category) - priority.indexOf(b.category))[0];
}

export function getOfferTags(tags) {
  return tags.filter(t => OFFER_CATEGORIES.includes(t.category)).slice(0, MAX_OFFERS);
}
