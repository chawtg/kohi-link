// Decorative harbour-contour lines and the route-line-to-van illustration for the sign-in
// brand panel. Inline SVG, aria-hidden, painted with design tokens through CSS classes.

export function HarbourContours({ className }: { className?: string }) {
  return (
    <svg
      aria-hidden="true"
      className={className ? `auth-contours ${className}` : 'auth-contours'}
      focusable="false"
      preserveAspectRatio="xMidYMid slice"
      viewBox="0 0 560 520"
    >
      <path d="M350 250C352 257 353 268 347 273C341 278 324 278 314 279C304 280 296 280 286 279C276 278 259 278 253 273C247 268 248 257 250 250C252 243 260 239 266 233C271 227 275 218 283 215C292 212 308 212 317 215C325 218 329 227 334 233C340 239 348 243 350 250Z" />
      <path d="M409 250C412 260 384 276 370 285C356 294 342 301 326 304C310 308 293 307 273 306C254 304 218 303 211 294C204 285 227 264 229 250C232 236 218 223 225 213C232 202 253 192 270 188C288 184 315 183 329 189C343 195 343 212 357 222C370 232 407 240 409 250Z" />
      <path d="M450 250C449 267 420 287 401 300C382 312 361 316 336 325C311 333 276 354 252 350C228 347 205 319 194 302C183 286 186 268 185 250C184 232 175 210 186 194C198 178 229 156 254 153C278 151 308 172 334 179C360 186 389 185 408 197C428 208 451 233 450 250Z" />
      <path d="M475 250C468 275 453 297 433 316C412 334 385 346 352 359C319 371 261 399 233 390C205 382 204 330 185 307C166 283 126 272 120 250C113 228 125 194 146 174C166 154 209 131 242 129C275 127 304 155 343 161C381 167 450 150 472 165C494 180 481 225 475 250Z" />
      <path d="M519 250C511 279 476 297 453 326C430 354 419 411 382 423C346 434 272 408 232 393C191 377 166 354 139 330C112 306 77 281 69 250C61 219 60 166 89 146C118 126 196 139 243 132C290 124 328 99 371 102C414 105 478 125 503 150C527 175 527 221 519 250Z" />
      <path d="M552 250C549 286 535 318 510 354C485 390 450 460 404 467C357 474 284 414 230 396C176 378 117 383 79 359C41 335 4 288 2 250C-1 212 27 157 65 134C104 111 178 127 234 111C289 95 352 36 400 40C449 45 499 104 524 139C550 174 554 214 552 250Z" />
      <path d="M566 250C575 298 645 372 617 407C589 441 467 451 399 457C331 463 269 454 209 441C148 429 86 412 36 380C-13 348 -97 289 -89 250C-80 211 40 181 87 145C135 109 143 55 197 33C250 12 349 4 411 18C473 32 540 80 566 118C592 157 558 202 566 250Z" />
      <path d="M74 40C73 46 68 50 62 55C56 60 47 68 40 68C33 68 25 59 19 55C13 50 6 46 4 40C3 34 6 24 12 21C18 18 31 21 40 20C49 20 62 18 68 21C74 24 76 34 74 40Z" />
      <path d="M108 40C106 51 94 59 83 69C71 79 54 98 40 98C26 98 11 77 -1 68C-13 58 -29 51 -32 40C-34 29 -28 8 -16 2C-4 -4 21 3 40 3C59 3 87 -6 98 0C110 7 111 29 108 40Z" />
      <path d="M138 40C139 58 138 84 122 96C105 107 66 113 40 112C14 111 -13 101 -33 89C-52 77 -77 56 -77 40C-76 24 -50 5 -30 -8C-11 -20 15 -34 40 -35C65 -36 103 -26 119 -14C136 -2 138 22 138 40Z" />
    </svg>
  )
}

// Four stops joined by one line that ends at a delivery van.
export function RouteLineVan({ className }: { className?: string }) {
  return (
    <svg
      aria-hidden="true"
      className={className ? `auth-route ${className}` : 'auth-route'}
      focusable="false"
      viewBox="0 0 420 120"
    >
      <path
        className="auth-route__line"
        d="M28 90C58 90 72 50 106 50S160 86 194 86S240 48 272 48H312"
        pathLength="1"
      />
      <circle className="auth-route__node" cx="28" cy="90" r="7" />
      <circle className="auth-route__node" cx="106" cy="50" r="7" />
      <circle className="auth-route__node" cx="194" cy="86" r="7" />
      <circle className="auth-route__node auth-route__node--last" cx="272" cy="48" r="7" />
      <g className="auth-route__van">
        <rect className="auth-route__van-body" x="314" y="26" width="52" height="42" rx="5" />
        <path className="auth-route__van-cab" d="M366 38h14l16 16v14h-30Z" />
        <path className="auth-route__van-window" d="M372 43h6l9 11h-15Z" />
        <circle className="auth-route__wheel" cx="334" cy="70" r="8" />
        <circle className="auth-route__wheel" cx="382" cy="70" r="8" />
      </g>
    </svg>
  )
}
