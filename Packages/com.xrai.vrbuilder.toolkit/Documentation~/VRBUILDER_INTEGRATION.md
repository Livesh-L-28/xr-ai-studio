# VR Builder Integration

All Behaviors inherit `VRBuilder.Core.Behaviors.Behavior<TData>` and Conditions inherit `VRBuilder.Core.Conditions.Condition<TData>` using `[DataContract(IsReference = true)]`, `[DataMember]`, and `[JsonConstructor, Preserve]`.
Menu items inherit `MenuItem<IBehavior>` / `MenuItem<ICondition>` under `XR AI Toolkit/...`.
Normal stage completion preserves committed session state for transition conditions; `FastForward()` and interruptions cancel in-flight requests and never trigger false success.
