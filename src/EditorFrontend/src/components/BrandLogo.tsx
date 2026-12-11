export function BrandLogo({ size = 22 }: { size?: number }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      aria-hidden="true"
    >
      <path
        d="M12 2.5L20.5 7.4V16.6L12 21.5L3.5 16.6V7.4L12 2.5Z"
        stroke="#3B82F6"
        strokeWidth="1.75"
        strokeLinejoin="round"
      />
      <path
        d="M12 2.5V12M12 12L20.5 7.4M12 12L3.5 7.4"
        stroke="#60A5FA"
        strokeWidth="1.4"
        strokeLinejoin="round"
      />
      <path
        d="M12 12V21.5"
        stroke="#E6EAF2"
        strokeWidth="1.5"
        strokeLinecap="round"
      />
      <circle cx="12" cy="12" r="2" fill="#3B82F6" />
    </svg>
  )
}
