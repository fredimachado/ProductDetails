import { useState } from "react";
import { PRODUCT_IMAGES } from "./productImages";

const fieldClass = "rounded-md border border-border bg-bg px-3 py-2";

export default function ProductForm({ product, onSave, onCancel }) {
  const [image, setImage] = useState(product?.image ?? PRODUCT_IMAGES[0]);
  const [error, setError] = useState("");
  const [pending, setPending] = useState(false);
  const onSale = product?.wasPrice != null;
  const title = product ? `Edit ${product.stockcode}` : "Add product";

  async function handleSubmit(event) {
    event.preventDefault();
    const fields = new FormData(event.currentTarget);
    setError("");
    setPending(true);
    try {
      await onSave({
        stockcode: fields.get("stockcode"),
        name: fields.get("name"),
        description: fields.get("description"),
        image,
        price: Number(fields.get("price")),
      });
    } catch (error) {
      setError(error.message);
    } finally {
      setPending(false);
    }
  }

  return (
    <form
      onSubmit={handleSubmit}
      aria-labelledby="product-form-title"
      className="max-w-xl rounded-md border border-border bg-surface p-4"
    >
      <h3 id="product-form-title" className="mb-4 text-lg font-bold">{title}</h3>
      <fieldset disabled={pending} className="flex flex-col gap-4">
        <label className="flex flex-col gap-1">
          Stockcode
          <input
            name="stockcode"
            defaultValue={product?.stockcode}
            required
            maxLength={10}
            readOnly={Boolean(product)}
            autoFocus={!product}
            className={fieldClass}
          />
        </label>
        <label className="flex flex-col gap-1">
          Name
          <input name="name" defaultValue={product?.name} required maxLength={50} autoFocus={Boolean(product)} className={fieldClass} />
        </label>
        <label className="flex flex-col gap-1">
          Description
          <textarea name="description" defaultValue={product?.description} required maxLength={2000} rows={3} className={fieldClass} />
        </label>
        <div className="flex items-end gap-3">
          <div className="flex grow flex-col gap-1">
            <label htmlFor="product-image">Image</label>
            <select id="product-image" value={image} onChange={(event) => setImage(event.target.value)} required className={fieldClass}>
              {PRODUCT_IMAGES.map((option) => <option key={option} value={option}>{option}</option>)}
            </select>
          </div>
          <img
            src={`/images/products/${image}-sm.png`}
            alt={`${image} preview`}
            className="size-16 rounded-md border border-border bg-bg object-contain"
          />
        </div>
        <label className="flex flex-col gap-1">
          Regular price
          <input
            name="price"
            type="number"
            defaultValue={product?.wasPrice ?? product?.price}
            min="0"
            step="any"
            required
            aria-describedby={onSale ? "product-sale-note" : undefined}
            className={fieldClass}
          />
        </label>
        {onSale && (
          <p id="product-sale-note" className="text-text-muted">
            On sale for ${product.price.toFixed(2)} — the sale price is kept
          </p>
        )}
        {error && <p role="alert" className="whitespace-pre-line text-text">{error}</p>}
        <div className="flex flex-wrap gap-2">
          <button type="submit" className="rounded-md bg-primary px-4 py-2 font-semibold text-on-primary disabled:opacity-60">
            Save product
          </button>
          <button type="button" onClick={onCancel} className="rounded-md border border-border bg-bg px-4 py-2">
            Cancel
          </button>
        </div>
      </fieldset>
    </form>
  );
}
