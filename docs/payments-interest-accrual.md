# Payments interest accrual

Payments accrues simple interest on the account's outstanding principal only.
Accrued interest and additional costs are never included in the interest base.
Principal paid reduces the base for subsequent accruals; a zero remaining
principal earns no additional interest. The account model has no closed-account
state, so there is no separate closed-account rule.

The calculation uses **Actual/365 Fixed**: elapsed UTC time is expressed as
fractional days and divided by 365, including during leap years. Accrual is
performed at application startup and then every 24 hours. Each calculation
rounds to two decimal places using midpoint-away-from-zero rounding; the
fractional-cent remainder is persisted and carried forward. The persisted
calculation timestamp makes retries and restarts idempotent.

`InterestAccrual:AnnualRatePercent` sets the default annual percentage rate for
new interest-bearing accounts. It defaults to `0`, so no interest is charged
until an approved rate is configured. A rate explicitly supplied when creating
an account overrides that default, and the selected rate is persisted on that
account. Configure the deployment with
`payments.interestAccrual.annualRatePercent` in Helm or
`INTEREST_ACCRUAL_ANNUAL_RATE_PERCENT` in Docker Compose. Rates are validated
between 0 and 1000 percent; no business rate is assumed by the application.
