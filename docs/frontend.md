## Frontend Integration Guidelines

RequestGuardKit protects your API against duplicate executions by using an `Idempotency-Key` HTTP header.

To benefit from this functionality, frontend developers must generate and reuse the same idempotency key for the lifetime of a single logical operation.

### 1. Generate the key once per operation

An idempotency key identifies a single logical operation, such as creating an order, submitting a form, or processing a payment.

**Important:** Do not generate a new idempotency key every time the request handler is called.

❌ **Incorrect implementation**

```typescript
const handlePayment = async () => {
    // A new key is generated every time the user clicks.
    const idempotencyKey = crypto.randomUUID();

    await fetch("/api/payment", {
        method: "POST",
        headers: {
            "Idempotency-Key": idempotencyKey
        }
    });
};
```

In this example, every click generates a different key. Consequently, the API considers every request a new operation and processes each one independently.

For example:

| User action | Generated key | API behavior |
|---|---|---|
| First click | Key A | Processes payment |
| Second click | Key B | Processes payment again |
| Third click | Key C | Processes payment again |

This defeats the purpose of idempotency.

### 2. Reuse the same key for retries

Generate the key when a new operation is initiated and reuse it for every subsequent request related to that operation.

✅ **Correct implementation**

```typescript
const idempotencyKey = crypto.randomUUID();

const handlePayment = async () => {
    await fetch("/api/payment", {
        method: "POST",
        headers: {
            "Content-Type": "application/json",
            "Idempotency-Key": idempotencyKey
        }
    });
};
```

Now, even if the user clicks the button multiple times, every request uses the same idempotency key.

| User action | Idempotency key | API behavior |
|---|---|---|
| First click | Key A | Processes payment |
| Second click | Key A | Returns original response |
| Third click | Key A | Returns original response |

The API executes the operation once and replays the original response for subsequent matching requests.

### 3. Generate a new key for a new operation

An idempotency key must not be reused for unrelated operations.

Once an operation has completed successfully, generate a new key when the user initiates another operation.

```typescript
let idempotencyKey = crypto.randomUUID();

const handlePayment = async () => {
    const response = await fetch("/api/payment", {
        method: "POST",
        headers: {
            "Content-Type": "application/json",
            "Idempotency-Key": idempotencyKey
        }
    });

    if (response.ok) {
        // Prepare a new key for the next payment.
        idempotencyKey = crypto.randomUUID();
    }
};
```

This is a simplified example. In production, make sure the key is retained until the outcome of the current operation is known.

### 4. Important rules to remember

| Scenario | Expected key behavior |
|---|---|
| User clicks the submit button multiple times | Reuse the same key |
| Request times out | Reuse the same key when retrying |
| Network connection is interrupted | Reuse the same key when retrying |
| User refreshes the page while the outcome is unknown | Recover and reuse the same key |
| User initiates a completely new operation | Generate a new key |
| User makes another payment or creates another order | Generate a new key |

**Important considerations:**

- Generate one key per logical operation, not per HTTP request.
- Never generate a new key simply because a request timed out or failed to return a response. The server may already have processed it.
- Persist the key for the lifetime of the operation when necessary. Component state alone may not survive a page refresh. Session storage or another suitable client-side operation store can be used.
- Disable buttons while requests are being processed to improve the user experience. However, frontend button disabling is not a replacement for backend idempotency.
- Do not reuse an idempotency key for a different request payload. RequestGuardKit can reject requests that reuse a key with a different payload.

### Golden Rule

> **One logical operation = One idempotency key = One execution.**

The same key must be reused for every retry of the same operation. A new key must be generated only when the user initiates a new, independent operation.

RequestGuardKit handles duplicate request protection on the backend, while the frontend is responsible for correctly managing and reusing idempotency keys.

---