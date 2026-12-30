# Setting money aside first: a gateway for language models that keeps budgets under parallel requests

Mohammed Aflah, 2026. Technical report, not peer reviewed.

## Abstract

Applications that call language models pay for each token, and the price of a call is known only after the answer. A gateway that checks a budget before a call and adds the cost afterwards can overspend badly when many calls run at once. This report describes a gateway that works out the most a call can cost, sets that amount aside in one locked step, and replaces it by the real cost later. It also moves to another provider when one fails, and it counts a call without an answer at its full amount, since it may still be billed. In 300 trials with 100 parallel callers, no trial overspent (95% range 0 to 1.3%), and the middle bill was 90.3% of the budget. The check-first method overspent in all 300 trials, with a middle bill of 540%. In a second test with 10,000 pairs of calls, the gateway added 0.240 ms at the median. Both tests used a stand-in provider on the same computer, and no real model was called. The method is an old idea from databases, applied to a new kind of cost.

## Introduction

A company with several applications on language models has the same problems in each of them: who may call which model, how much each may spend, and what happens when a provider is down. A gateway solves these in one place.

Budgets are the difficult part. The cost of a call depends on the length of the answer, which is unknown at the start. Suppose 100 requests arrive together, and each of them sees that the budget still has room. All of them are sent, and the bill is many times the budget.

The questions of this report are:

1. Does setting aside the highest possible cost keep the budget under a burst, also with failures and lost answers?
2. How much of the budget stays unused because of this caution?
3. How much time does the gateway add to a call?

Nothing here is a new algorithm. What the project adds is a small, complete implementation with one clear rule, and a test in which the provider keeps its own bill, so the gateway is not judged by its own count.

## Related work

Holding back a part of a shared amount before a transaction ends is known in databases as the escrow method, described by O'Neil [1]. The budget rule here is a simple case of it.

Gateways and circuit breakers are common patterns for services, and Montesi and Weber describe both [2]. A circuit breaker stops calls to a service that keeps failing and later lets one through as a trial. Dean and Barroso explain why slow answers matter in systems with many parts [3]. That is one reason for the time limits used here.

Several works lower the cost of language models by choosing the model for each question. FrugalGPT asks cheap models first and stops when an answer seems good enough [4]. Hybrid LLM [5] and RouteLLM [6] learn which questions need the stronger model, and RouterBench compares such routers [7]. This gateway does not judge questions or answers. It follows a fixed order of providers and controls money and failure. A learned router could be added in front of it.

## Method

**The path of a request.**

```
find the application by the hash of its key
check that it may use the model name
take one token from its rate bucket, or refuse
return a saved answer if the same request was answered before
for each provider in the fixed order:
    skip it if its breaker is open
    worst = price_in * most_input_tokens + price_out * max_tokens
    if spent + reserved + worst > budget: refuse        (locked)
    reserved += worst                                   (same lock)
    call the provider with a time limit
    on an answer:         spent += real cost, reserved -= worst, return it
    on a clean failure:   reserved -= worst, try the next provider
    on no answer:         spent += worst,    reserved -= worst, try the next
```

**The upper limit on input tokens.** A token stands for at least one byte of text. So the number of bytes, plus 16 for each message and 64 for the request, is taken as a safe limit. The limit on output tokens is set by the request.

**The rule.** At every moment, for each application and day,

```
spent + reserved <= budget
```

The test and the addition happen under one lock, so two requests cannot both take the last part. The real bill can pass the budget only if a call costs more than its worst case. That needs a wrong price in the settings, or a token that stands for less than one byte.

**Crashes.** The charge is written to the database at its highest cost before the call and corrected afterwards. If the program stops in between, the high amount stays.

**Which failures move on.** A refusal for too many requests (429), a server error, a failed connection or a wrong key of the gateway itself leads to the next provider, and nothing is spent. A refusal of the request itself (400, 413, 422) is returned at once, because another provider would refuse it too. The meaning of the status codes follows the HTTP standard [8] and its extension [9].

**Breaker.** After three failures in a row the provider is left alone for 30 seconds. Then one trial call decides. Results from calls that began before the last change of state are ignored.

**Rate limit.** A token bucket holds a short burst and refills steadily.

**Saved answers.** The key of a saved answer is a SHA-256 hash over the application, model, limit, system text and messages, each written with its length. Answers are never shared between applications.

**Records.** Every decision is stored with its reason. The text of the messages is not kept unless this is switched on.

## Experiments

Both tests ran on a shared GitHub computer (4 processors, Ubuntu 26.04.1 LTS, .NET 11.0.1) on 29 December 2026. A stand-in provider on its own local HTTP port plays the model.

**Budget under a burst.** In each of 300 trials, 100 callers start together, and each sends 8 requests in turn over HTTP for one application. The budget covers 10 calls at their highest cost. The stand-in

- takes 0 to 20 ms,
- fails one call in ten without billing it,
- bills one call in twenty but answers after the time limit,
- draws the length of each answer evenly between 1 and the limit of 2,000 tokens,
- and keeps its own bill.

After a refusal a caller waits 25 ms. A trial counts as overspent if the bill of the stand-in is above the budget. The breaker is set so high that it does not end a trial early.

**Comparison.** The obvious method checks what is spent before a call and adds the cost after it. It runs with the same callers and calls the stand-in directly. It shows that the test can catch overspending.

**Added time.** Each pair times one direct call and one call through the real server with SQLite storage, taking turns to go first. There are 5 rounds of 2,000 pairs after 5,000 warm-up pairs each. The difference within a pair is the added time.

**Ranges.** Shares have 95% Wilson ranges [10]. Medians and 95th percentiles have ranges from ranks, which treat the pairs as independent.

## Results

**Budget under a burst, 300 trials**

| Method | Trials that overspent | 95% range | Middle bill | Highest bill |
|---|---|---|---|---|
| Set aside first (this gateway) | 0 | 0 to 1.3% | 90.3% of the budget | 99.0% |
| Check first, add afterwards | 300 | 98.7 to 100% | 540% | 626% |

The gateway's own count was below the bill of the provider in 0 of 300 trials.

**Time of a call, 10,000 pairs, one at a time**

| Call | Median | 95th percentile |
|---|---|---|
| Directly to the provider | 0.073 ms (0.072 to 0.073) | 0.180 ms (0.178 to 0.182) |
| Through the gateway | 0.314 ms (0.312 to 0.315) | 0.690 ms (0.679 to 0.707) |
| Added by the gateway | 0.240 ms (0.239 to 0.241) | 0.523 ms (0.514 to 0.531) |
| Inside the gateway's own code, without HTTP | 0.077 ms (0.076 to 0.077) | 0.134 ms (0.131 to 0.138) |

The medians of the added time in the five rounds were 0.462, 0.231, 0.231, 0.227 and 0.222 ms.

![Measured time and budget, as the site shows them](pictures/measurements-dark.png)

## Discussion

The first question has a clear answer in this test: the rule held in every trial, also with failed calls and lost answers. The range says that up to 1.3% of trials could still overspend by chance, but the rule itself allows no such case as long as prices and the byte limit are right. The test is a check of the code more than of the idea.

The price of caution is small here but real. The middle trial used 90.3% of the budget. The rest went to calls counted at full cost because no answer came in time, and to room that no worst case would fit into. In a burst, some requests are refused that would have fitted at their real cost.

The size of the overspending without a reservation depends on the test. With 100 callers and room for 10 worst cases it is large by design. With one caller it would hardly occur. The result shows a risk, not a typical loss.

The added time of about a quarter of a millisecond is small beside an answer from a language model, which usually takes far longer. That comparison was not measured here, since no model was called. The first round was twice as slow as the later ones, even after its warm-up calls. The narrow ranges of the table therefore understate the variation between runs, and the medians of the rounds are given for that reason.

## Limits

- No real provider was used in the measurements. The connection to a real Claude model is tested against a stand-in and has not been run with a real key.
- The provider, the gateway and the callers shared one process and one computer. Real network conditions are missing.
- Time was measured one call at a time, not under load.
- The guarantee holds for one gateway on one database. Several gateways would need a shared ledger.
- A power cut can lose the last entries in the database.
- Calls that time out count at their highest cost, so a slow provider can use up a budget faster than its real bill.
- No streaming, no tools and no images.
- The breaker and the change of provider are covered by unit tests. Their effect on availability was not measured.

## Ethics and safe use

The gateway sees every message that passes through it. It therefore keeps only decisions and costs by default, and saved answers are separate for each application. Only a hash of each key is stored.

The server listens on the local computer over plain HTTP. Before other machines use it, it needs HTTPS in front. A budget is a limit on money, and it does not judge what the models are used for.

Providers, models, applications and messages in the demo are invented.

## Reproducing this work

With the .NET 11 SDK and Node.js 20 or newer:

```
dotnet test
cd web && npm install && npm test
dotnet run -c Release --project measure/Gateway.Measure -- results/measurements.json
```

The workflow `.github/workflows/measure.yml` runs the measurement on GitHub and saves `results/measurements.json`, from which all numbers here are taken. The delays, failures and answer lengths of the stand-in come from an unseeded random source, so a new run gives slightly different shares. The single times of the 10,000 pairs are not stored, only their summary.

## References

1. P. E. O'Neil. The Escrow transactional method. ACM Transactions on Database Systems 11(4), 405-430, 1986. https://doi.org/10.1145/7239.7265
2. F. Montesi, J. Weber. Circuit Breakers, Discovery, and API Gateways in Microservices. 2016. https://arxiv.org/abs/1609.05830
3. J. Dean, L. A. Barroso. The tail at scale. Communications of the ACM 56(2), 74-80, 2013. https://doi.org/10.1145/2408776.2408794
4. L. Chen, M. Zaharia, J. Zou. FrugalGPT: How to Use Large Language Models While Reducing Cost and Improving Performance. 2023. https://arxiv.org/abs/2305.05176
5. D. Ding, A. Mallick, C. Wang, R. Sim, S. Mukherjee, V. Ruhle, L. V. S. Lakshmanan, A. H. Awadallah. Hybrid LLM: Cost-Efficient and Quality-Aware Query Routing. 2024. https://arxiv.org/abs/2404.14618
6. I. Ong, A. Almahairi, V. Wu, W.-L. Chiang, T. Wu, J. E. Gonzalez, M. W. Kadous, I. Stoica. RouteLLM: Learning to Route LLMs with Preference Data. 2024. https://arxiv.org/abs/2406.18665
7. Q. J. Hu, J. Bieker, X. Li, N. Jiang, B. Keigwin, G. Ranganath, K. Keutzer, S. K. Upadhyay. RouterBench: A Benchmark for Multi-LLM Routing System. 2024. https://arxiv.org/abs/2403.12031
8. R. Fielding, M. Nottingham, J. Reschke (editors). HTTP Semantics. RFC 9110, 2022. https://doi.org/10.17487/RFC9110
9. M. Nottingham, R. Fielding. Additional HTTP Status Codes. RFC 6585, 2012. https://doi.org/10.17487/RFC6585
10. E. B. Wilson. Probable Inference, the Law of Succession, and Statistical Inference. Journal of the American Statistical Association 22(158), 209-212, 1927. https://doi.org/10.1080/01621459.1927.10502953
