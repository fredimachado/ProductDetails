import ProductPrice from "./ProductPrice";
import ProductTag from "./ProductTag"
import ProductTagTop from "./ProductTagTop";
import { getFlagTag, getOfferTags } from "./productTags";

const ProductTile = ({ product }) => {
  const flag = getFlagTag(product.tags);
  const offers = getOfferTags(product.tags);

  return (
    <article className="flex flex-col gap-3">
      <div className="relative flex aspect-square items-center justify-center rounded-md">
        <img
          src={`images/products/${product.image}-sm.png`}
          className="size-full object-contain"
          alt={product.name}
        />
        {flag && (
          <div className="absolute top-0 right-0">
            <ProductTagTop tag={flag} />
          </div>
        )}
      </div>
      <div className="flex flex-col gap-1">
        <ProductPrice price={product.price} wasPrice={product.wasPrice} />
        {offers.length > 0 && (
          <div className="flex flex-col gap-1">
            {offers.map((tag, index) =>
              <ProductTag key={index} tag={tag} />
            )}
          </div>
        )}
        <h3 className="text-base leading-5 text-text">{product.name}</h3>
      </div>
    </article>
  )
}

export default ProductTile
