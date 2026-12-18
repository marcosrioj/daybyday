// The illustration contains no calendar data from the vault.
export function PlannerBlueprint() {
  return (
    <div className="blueprint" aria-hidden="true">
      <svg
        viewBox="0 0 540 520"
        fill="none"
        stroke="white"
        strokeWidth="1.4"
        strokeLinejoin="round"
      >
        <defs>
          <linearGradient id="cover" x2="1" y2="1">
            <stop stopColor="#75a6ff" />
            <stop offset=".5" stopColor="#356aff" />
            <stop offset="1" stopColor="#1237b7" />
          </linearGradient>
          <linearGradient id="edge" x2="1" y2="0">
            <stop stopColor="#457cff" />
            <stop offset=".65" stopColor="#1538a9" />
            <stop offset="1" stopColor="#09257b" />
          </linearGradient>
          <linearGradient id="gold" x2=".3" y2="1">
            <stop stopColor="#fff3ae" />
            <stop offset="1" stopColor="var(--sun)" />
          </linearGradient>
          <pattern id="hatching" width="5" height="5" patternUnits="userSpaceOnUse">
            <path d="M0 5 5 0" strokeOpacity=".45" />
          </pattern>
        </defs>

        <g strokeDasharray="5 6" opacity=".45">
          <path d="M12 288 430 47M20 362 530 68M96 436 534 183M253 511 527 353" />
          <path d="m26 172 464 268M8 268l410 237M91 74l434 251M175 23l338 195" />
          <path d="M49 115v312M306 24v470M461 92v315M161 41v420" />
        </g>

        {/* The cover and pages share an isometric plane. */}
        <g transform="matrix(.866 .5 -.54 .735 206 45)">
          <rect
            x="25"
            y="39"
            width="306"
            height="301"
            rx="20"
            fill="#0a2589"
            stroke="none"
            opacity=".44"
          />
          {[26, 18, 13, 8, 3].map((offset) => (
            <rect
              key={offset}
              x={offset * 0.55}
              y={offset}
              width="306"
              height="301"
              rx="18"
              fill="url(#edge)"
              strokeOpacity={offset === 26 ? 1 : 0.65}
            />
          ))}
          <rect width="306" height="301" rx="18" fill="url(#cover)" />
          <path d="M0 65h306" />
          <path d="M0 65h306v8H0z" fill="url(#hatching)" stroke="none" />
          <path
            d="M21 51h40m-35 0a15 15 0 0 1 30 0M41 28v-6M21 32l5 4M61 32l-5 4"
            stroke="#ffe18b"
            strokeWidth="3"
            strokeLinecap="round"
          />
          <path d="M76 45h66m10 0h26" strokeWidth="5" strokeLinecap="round" opacity=".85" />
          <path d="M232 45h52" strokeWidth="4" strokeDasharray="4 4" />
          {[32, 80, 128, 176, 224, 272].map((x) => (
            <g key={x} transform={`translate(${x} 14)`}>
              <circle r="7" fill="#132f95" />
              <path
                d="M0 0c-27-24 1-58 16-24"
                stroke="#172e70"
                strokeWidth="10"
                strokeLinecap="round"
              />
              <path
                d="M0 0c-27-24 1-58 16-24"
                stroke="url(#gold)"
                strokeWidth="7"
                strokeLinecap="round"
              />
              <path d="M-6-6q-11-18 2-29" strokeWidth="2" strokeLinecap="round" />
            </g>
          ))}
          {Array.from({ length: 35 }, (_, index) => (
            <g
              key={index}
              transform={`translate(${20 + (index % 7) * 39} ${100 + Math.floor(index / 7) * 37})`}
            >
              {index < 7 && (
                <path d="M7-11h18" strokeWidth="3" strokeLinecap="round" opacity=".85" />
              )}
              <rect
                width="31"
                height="29"
                rx="5"
                fill={index === 16 ? "url(#gold)" : index % 7 > 4 ? "url(#hatching)" : "#ffffff12"}
                strokeOpacity={index === 16 ? 1 : 0.66}
              />
              {[3, 8, 9, 16].includes(index) && (
                <path
                  d="m7 14 6 6 11-12"
                  stroke={index === 16 ? "#183438" : "white"}
                  strokeWidth="3"
                  strokeLinecap="round"
                />
              )}
            </g>
          ))}
          <path d="M22 283h90m10 0h34" strokeDasharray="2 4" />
        </g>

        {/* A raised clock overlaps the corner of the pad. */}
        <g transform="matrix(.9 .32 -.14 .95 402 320)">
          <circle cx="7" cy="11" r="78" fill="url(#edge)" />
          <circle r="78" fill="url(#cover)" strokeWidth="2" />
          <circle r="70" fill="#214cd4" />
          <circle r="61" strokeDasharray="1.4 4.99" strokeWidth="6" />
          {Array.from({ length: 12 }, (_, hour) => (
            <path key={hour} d="M0-65v10" strokeWidth="3" transform={`rotate(${hour * 30})`} />
          ))}
          <path d="m-27 -20 27 20 25-39" strokeWidth="6" strokeLinecap="round" />
          <path d="M-8-12 30 43" stroke="#ffdd7d" strokeWidth="2" />
          <circle r="6" fill="url(#gold)" />
        </g>
      </svg>
    </div>
  );
}
