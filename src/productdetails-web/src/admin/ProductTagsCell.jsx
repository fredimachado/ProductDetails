const MANUAL_TAGS = [
  { category: "New", label: "New" },
  { category: "BestSeller", label: "Best Seller" },
  { category: "Clearance", label: "Clearance" },
];

const MANUAL_CATEGORIES = new Set(MANUAL_TAGS.map((tag) => tag.category));

export default function ProductTagsCell({ product, disabled, onAssign, onRemove }) {
  const tags = product.tags ?? [];
  const assigned = new Set(tags.map((tag) => tag.category));
  const available = MANUAL_TAGS.filter((tag) => !assigned.has(tag.category));

  return (
    <div className="flex flex-wrap items-center gap-1.5">
      {tags.map((tag) => (
        <span
          key={`${tag.category}-${tag.text}`}
          className="inline-flex items-center gap-1 rounded-md border border-border bg-surface px-1.5 py-0.5 text-sm"
        >
          {tag.text}
          {MANUAL_CATEGORIES.has(tag.category) && (
            <button
              type="button"
              aria-label={`Remove ${tag.text} from ${product.stockcode}`}
              disabled={disabled}
              onClick={() => onRemove(tag.category)}
              className="leading-none text-text-muted disabled:opacity-60"
            >
              ×
            </button>
          )}
        </span>
      ))}
      {available.length > 0 && (
        <select
          aria-label={`Add tag to ${product.stockcode}`}
          value=""
          disabled={disabled}
          onChange={(e) => onAssign(e.target.value)}
          className="rounded-md border border-border bg-surface px-1.5 py-0.5 text-sm disabled:opacity-60"
        >
          <option value="" disabled>
            Add tag…
          </option>
          {available.map((tag) => (
            <option key={tag.category} value={tag.category}>
              {tag.label}
            </option>
          ))}
        </select>
      )}
    </div>
  );
}
