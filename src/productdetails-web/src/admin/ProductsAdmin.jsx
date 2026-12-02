import { gql } from "@apollo/client";
import { useQuery } from "@apollo/client/react";
import { useState } from "react";
import ProductForm from "./ProductForm";
import ProductTagsCell from "./ProductTagsCell";
import { assignProductTag, insertProduct, removeProductTag, updateProduct } from "./adminApi";

const PRODUCTS_QUERY = gql`
  query AdminProducts {
    products {
      stockcode
      name
      description
      image
      price
      wasPrice
      tags {
        category
        text
      }
    }
  }
`;

export default function ProductsAdmin({ token }) {
  const { data, loading, error, refetch } = useQuery(PRODUCTS_QUERY, { fetchPolicy: "network-only" });
  const [editor, setEditor] = useState(null);
  const [tagPending, setTagPending] = useState(false);
  const [tagError, setTagError] = useState(null);
  const products = data?.products ?? [];

  async function saveProduct(product) {
    if (editor.product) {
      await updateProduct(token, product);
    } else {
      if (products.some((existing) => existing.stockcode === product.stockcode)) {
        throw new Error(`Product ${product.stockcode} already exists`);
      }
      await insertProduct(token, product);
    }

    try {
      await refetch();
    } finally {
      setEditor(null);
    }
  }

  async function changeTag(apiCall, stockcode, category) {
    setTagError(null);
    setTagPending(true);
    try {
      await apiCall(token, stockcode, category);
      await refetch();
    } catch (err) {
      setTagError(err.message);
    } finally {
      setTagPending(false);
    }
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex items-center justify-between gap-4">
        <h2 className="text-lg font-bold">Products</h2>
        <button
          type="button"
          disabled={!data || editor !== null}
          onClick={() => setEditor({})}
          className="rounded-md bg-primary px-4 py-2 font-semibold text-on-primary disabled:opacity-60"
        >
          Add product
        </button>
      </div>
      {editor && (
        <ProductForm product={editor.product} onSave={saveProduct} onCancel={() => setEditor(null)} />
      )}
      {error && <p role="alert">{error.message}</p>}
      {tagError && <p role="alert">{tagError}</p>}
      {loading && !data && <p role="status" className="text-text-muted">Loading products…</p>}
      {data && (
        <div className="overflow-x-auto rounded-md border border-border">
          <table aria-label="Products" className="w-full text-left">
            <thead className="bg-surface">
              <tr>
                <th scope="col" className="px-3 py-2">Image</th>
                <th scope="col" className="px-3 py-2">Stockcode</th>
                <th scope="col" className="px-3 py-2">Name</th>
                <th scope="col" className="px-3 py-2 text-right">Price</th>
                <th scope="col" className="px-3 py-2 text-right">Was price</th>
                <th scope="col" className="px-3 py-2">Tags</th>
                <th scope="col" className="px-3 py-2 text-right">Actions</th>
              </tr>
            </thead>
            <tbody>
              {products.map((product) => (
                <tr key={product.stockcode} className="border-t border-border">
                  <td className="px-3 py-2">
                    <img
                      src={`/images/products/${product.image}-sm.png`}
                      alt=""
                      className="size-10 object-contain"
                    />
                  </td>
                  <td className="whitespace-nowrap px-3 py-2">{product.stockcode}</td>
                  <td className="px-3 py-2">{product.name}</td>
                  <td className="px-3 py-2 text-right tabular-nums">${product.price.toFixed(2)}</td>
                  <td className="px-3 py-2 text-right text-text-muted tabular-nums">
                    {product.wasPrice == null ? "—" : `$${product.wasPrice.toFixed(2)}`}
                  </td>
                  <td className="px-3 py-2">
                    <ProductTagsCell
                      product={product}
                      disabled={tagPending || editor !== null}
                      onAssign={(category) => changeTag(assignProductTag, product.stockcode, category)}
                      onRemove={(category) => changeTag(removeProductTag, product.stockcode, category)}
                    />
                  </td>
                  <td className="px-3 py-2 text-right">
                    <button
                      type="button"
                      aria-label={`Edit ${product.stockcode}`}
                      disabled={editor !== null}
                      onClick={() => setEditor({ product })}
                      className="rounded-md border border-border bg-surface px-3 py-1 disabled:opacity-60"
                    >
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
