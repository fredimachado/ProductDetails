import ProductTile from "./ProductTile";
import { gql } from "@apollo/client";
import { useQuery } from "@apollo/client/react";
import { loadErrorMessages, loadDevMessages } from "@apollo/client/dev";
import { useProductsChanged } from "./useProductsChanged";

loadDevMessages();
loadErrorMessages();
  
const PRODUCTS_QUERY = gql`
  {
    products {
      description
      image
      name
      price
      wasPrice
      stockcode
      tags {
        category
        kind
        text
        value
      }
    }
  }
`;


const ProductList = () => {
  const { data, loading, error, refetch } = useQuery(PRODUCTS_QUERY);
  useProductsChanged(() => refetch());

  if (loading && !data) return "Loading...";
  if (error) return <pre>{error.message}</pre>

  return (
    <section className="px-10 pt-8 pb-12">
      <div className="mx-auto flex max-w-[1440px] flex-col gap-4">
        <h2 className="text-lg leading-7 font-extrabold tracking-[-0.02em] text-text">Music gear</h2>
        <div className="grid grid-cols-[repeat(auto-fill,minmax(156px,1fr))] gap-x-4 gap-y-8">
        {data.products.map((product) =>
          <ProductTile key={product.stockcode} product={product} />
        )}
        </div>
      </div>
    </section>
  )
}

export default ProductList
