Summary of the change.
- Added retry logic for transient failures
- Added a circuit breaker around the downstream call
- Increased the default timeout to 30s
