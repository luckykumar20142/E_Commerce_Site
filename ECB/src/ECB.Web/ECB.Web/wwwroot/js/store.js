window.ecbPay = (options) => {
    return new Promise((resolve) => {
        if (!window.Razorpay) {
            resolve(null);
            return;
        }
        const rzp = new Razorpay({
            key: options.key,
            amount: options.amount,
            currency: options.currency || "INR",
            name: "QuickShoppingKart",
            description: options.description,
            order_id: options.order_id,
            prefill: options.prefill || {},
            theme: { color: "#0a6c74" },
            handler: (response) => resolve(response),
            modal: { ondismiss: () => resolve(null) }
        });
        rzp.open();
    });
};
