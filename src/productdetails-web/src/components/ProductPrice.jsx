const ProductPrice = ({ price, wasPrice }) => {
  const [dollars, cents] = price.toFixed(2).split(".");

  return (
    <div className="flex items-start gap-1.5">
      <p className="flex items-start text-text" aria-label={`$${price.toFixed(2)}`}>
        <span className="text-[13px] leading-[18px] font-bold">$</span>
        <span className="text-price leading-[26px] font-extrabold tracking-[-0.02em]">{dollars}</span>
        <span className="text-[13px] leading-[18px] font-bold">{cents}</span>
      </p>
      {wasPrice && (
        <s className="pt-1 text-sm leading-[18px] text-text-subtle">
          <span className="sr-only">Was </span>${wasPrice.toFixed(2)}
        </s>
      )}
    </div>
  )
}

export default ProductPrice
